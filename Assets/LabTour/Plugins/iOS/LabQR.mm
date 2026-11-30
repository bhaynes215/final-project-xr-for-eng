// Reads the lab's QR codes from ARKit's own camera frames and reports where each one is in the room.
#import <ARKit/ARKit.h>
#import <Vision/Vision.h>
#include <atomic>
#include <mutex>
#include <map>
#include <string>
#include <vector>
#include "LabQRCore.h"

typedef struct { int version; void* sessionPtr; } LabQRNativeSession;

// Matches LabTour.QrScanner.Hit in C#. Positions are in Unity session space (left-handed).
typedef struct {
    char name[32];
    float px, py, pz, nx, ny, nz, tx, ty, tz;
    float score, errorPx, sizePx;
} LabQRHit;

static std::map<std::string, std::vector<uint8_t>> gCodes;
static std::vector<LabQRHit> gHits;
static std::mutex gLock;
static std::atomic<bool> gBusy(false);
static float gSize = 0.03175f;
static int gFrames = 0;
static CFTimeInterval gLast = 0;
static dispatch_queue_t gQueue;

extern "C" void LabQR_Reset(float sizeMeters) {
    std::lock_guard<std::mutex> l(gLock);
    gCodes.clear();
    gHits.clear();
    gSize = sizeMeters;
}

extern "C" void LabQR_AddCode(const char* payload, const char* modules) {
    std::vector<uint8_t> m;
    for (const char* c = modules; *c; c++) if (*c == '0' || *c == '1') m.push_back(*c == '1');
    if (m.size() != labqr::N * labqr::N) return;
    std::lock_guard<std::mutex> l(gLock);
    gCodes[payload] = m;
}

extern "C" int LabQR_FramesRead() { return gFrames; }

extern "C" int LabQR_Poll(LabQRHit* out, int max) {
    std::lock_guard<std::mutex> l(gLock);
    int n = (int)std::min((size_t)max, gHits.size());
    for (int i = 0; i < n; i++) out[i] = gHits[i];
    gHits.clear();
    return n;
}

static void Read(CVPixelBufferRef pb, labqr::Camera cam, std::map<std::string, std::vector<uint8_t>> codes, float size, bool zoom) {
    VNDetectBarcodesRequest* req = [[VNDetectBarcodesRequest alloc] init];
    req.symbologies = @[ VNBarcodeSymbologyQR ];
    CGRect roi = zoom ? CGRectMake(0.25, 0.25, 0.5, 0.5) : CGRectMake(0, 0, 1, 1);
    req.regionOfInterest = roi;   // every other frame looks only at the middle, which helps small codes
    VNImageRequestHandler* h = [[VNImageRequestHandler alloc] initWithCVPixelBuffer:pb orientation:kCGImagePropertyOrientationUp options:@{}];
    if (![h performRequests:@[ req ] error:nil] || req.results.count == 0) return;

    CVPixelBufferLockBaseAddress(pb, kCVPixelBufferLock_ReadOnly);
    labqr::Image im = {(const uint8_t*)CVPixelBufferGetBaseAddressOfPlane(pb, 0), (int)CVPixelBufferGetWidthOfPlane(pb, 0),
                       (int)CVPixelBufferGetHeightOfPlane(pb, 0), (int)CVPixelBufferGetBytesPerRowOfPlane(pb, 0)};
    for (VNBarcodeObservation* o in req.results) {
        if (!o.payloadStringValue) continue;
        auto it = codes.find(o.payloadStringValue.UTF8String);
        if (it == codes.end()) continue;
        CGPoint q[4] = {o.topLeft, o.topRight, o.bottomRight, o.bottomLeft};
        double c[8];
        for (int i = 0; i < 4; i++) {
            c[2 * i] = (roi.origin.x + q[i].x * roi.size.width) * im.w;
            c[2 * i + 1] = (1 - (roi.origin.y + q[i].y * roi.size.height)) * im.h;
        }
        double score = labqr::refine(im, it->second.data(), c);
        if (score < 0.7) continue;
        labqr::Pose p;
        if (!labqr::pose(cam, c, size, p)) continue;
        LabQRHit hit = {};
        strncpy(hit.name, it->first.c_str(), sizeof(hit.name) - 1);
        hit.px = p.pos.x; hit.py = p.pos.y; hit.pz = -p.pos.z;        // ARKit → Unity: flip z
        hit.nx = p.normal.x; hit.ny = p.normal.y; hit.nz = -p.normal.z;
        hit.tx = p.top.x; hit.ty = p.top.y; hit.tz = -p.top.z;
        hit.score = score; hit.errorPx = p.errorPx;
        hit.sizePx = (std::hypot(c[2] - c[0], c[3] - c[1]) + std::hypot(c[6] - c[0], c[7] - c[1])) / 2;
        std::lock_guard<std::mutex> l(gLock);
        if (gHits.size() < 32) gHits.push_back(hit);
    }
    CVPixelBufferUnlockBaseAddress(pb, kCVPixelBufferLock_ReadOnly);
}

// Call every Unity frame with XRSessionSubsystem.nativePtr. Reads about ten camera frames a second.
extern "C" void LabQR_Tick(void* nativePtr) {
    if (!nativePtr || gBusy) return;
    CFTimeInterval now = CACurrentMediaTime();
    if (now - gLast < 0.09) return;
    LabQRNativeSession* ns = (LabQRNativeSession*)nativePtr;
    if (ns->version < 1 || !ns->sessionPtr) return;
    ARSession* session = (__bridge ARSession*)ns->sessionPtr;
    CVPixelBufferRef pb = NULL;
    labqr::Camera cam;
    @autoreleasepool {
        ARFrame* f = session.currentFrame;
        if (!f || f.camera.trackingState == ARTrackingStateNotAvailable) return;
        pb = f.capturedImage;
        if (!pb || CVPixelBufferGetPlaneCount(pb) < 1) return;
        CVPixelBufferRetain(pb);   // keep the pixels, not the frame
        simd_float3x3 K = f.camera.intrinsics;
        simd_float4x4 T = f.camera.transform;
        cam.fx = K.columns[0][0]; cam.fy = K.columns[1][1]; cam.cx = K.columns[2][0]; cam.cy = K.columns[2][1];
        auto v = [](simd_float4 c) { return labqr::V3{c.x, c.y, c.z}; };
        cam.r = v(T.columns[0]); cam.u = v(T.columns[1]); cam.b = v(T.columns[2]); cam.p = v(T.columns[3]);
    }
    gLast = now;
    gBusy = true;
    if (!gQueue) gQueue = dispatch_queue_create("labqr", dispatch_queue_attr_make_with_qos_class(DISPATCH_QUEUE_SERIAL, QOS_CLASS_USER_INITIATED, 0));
    std::map<std::string, std::vector<uint8_t>> codes;
    float size;
    { std::lock_guard<std::mutex> l(gLock); codes = gCodes; size = gSize; }
    bool zoom = (gFrames % 2) == 1;
    dispatch_async(gQueue, ^{
        @autoreleasepool { Read(pb, cam, codes, size, zoom); }
        CVPixelBufferRelease(pb);
        gFrames++;
        gBusy = false;
    });
}
