// Portable QR pose math (no Apple frameworks), so it can be tested off the phone.
#pragma once
#include <cmath>
#include <cstdint>
#include <cstring>
#include <algorithm>

namespace labqr {

const int N = 21;   // modules per side (version 1 QR code)

struct Image { const uint8_t* y; int w, h, stride; };

static inline bool sample(const Image& im, double x, double yy, double& v) {
    x -= 0.5; yy -= 0.5;                                   // pixel centers are at .5
    int ix = (int)std::floor(x), iy = (int)std::floor(yy);
    if (ix < 0 || iy < 0 || ix + 1 >= im.w || iy + 1 >= im.h) return false;
    double fx = x - ix, fy = yy - iy;
    const uint8_t* p = im.y + (size_t)iy * im.stride + ix;
    v = (p[0] * (1 - fx) + p[1] * fx) * (1 - fy) + (p[im.stride] * (1 - fx) + p[im.stride + 1] * fx) * fy;
    return true;
}

// Solves A x = b in place (n <= 8). Returns false if singular.
static bool solve(double* A, double* b, int n) {
    for (int c = 0; c < n; c++) {
        int p = c;
        for (int r = c + 1; r < n; r++) if (std::fabs(A[r * n + c]) > std::fabs(A[p * n + c])) p = r;
        if (std::fabs(A[p * n + c]) < 1e-12) return false;
        if (p != c) { for (int k = 0; k < n; k++) std::swap(A[p * n + k], A[c * n + k]); std::swap(b[p], b[c]); }
        for (int r = c + 1; r < n; r++) {
            double f = A[r * n + c] / A[c * n + c];
            for (int k = c; k < n; k++) A[r * n + k] -= f * A[c * n + k];
            b[r] -= f * b[c];
        }
    }
    for (int r = n - 1; r >= 0; r--) {
        for (int k = r + 1; k < n; k++) b[r] -= A[r * n + k] * b[k];
        b[r] /= A[r * n + r];
    }
    return true;
}

// Homography from the unit square (0,0) (1,0) (1,1) (0,1) to corners TL TR BR BL.
static void squareToQuad(const double c[8], double h[9]) {
    double x0 = c[0], y0 = c[1], x1 = c[2], y1 = c[3], x2 = c[4], y2 = c[5], x3 = c[6], y3 = c[7];
    double dx1 = x1 - x2, dx2 = x3 - x2, dx3 = x0 - x1 + x2 - x3;
    double dy1 = y1 - y2, dy2 = y3 - y2, dy3 = y0 - y1 + y2 - y3;
    double det = dx1 * dy2 - dx2 * dy1;
    double g = std::fabs(det) < 1e-12 ? 0 : (dx3 * dy2 - dx2 * dy3) / det;
    double k = std::fabs(det) < 1e-12 ? 0 : (dx1 * dy3 - dx3 * dy1) / det;
    h[0] = x1 - x0 + g * x1; h[1] = x3 - x0 + k * x3; h[2] = x0;
    h[3] = y1 - y0 + g * y1; h[4] = y3 - y0 + k * y3; h[5] = y0;
    h[6] = g; h[7] = k; h[8] = 1;
}

static inline void project(const double h[9], double u, double v, double& x, double& y) {
    double w = h[6] * u + h[7] * v + h[8];
    x = (h[0] * u + h[1] * v + h[2]) / w;
    y = (h[3] * u + h[4] * v + h[5]) / w;
}

// Code pattern (1 = dark), softened over `blur` modules, at module coordinates.
static double pattern(const uint8_t* m, double u, double v, double blur) {
    double sum = 0;
    const int K = 3;
    for (int a = 0; a < K; a++)
        for (int b = 0; b < K; b++) {
            int x = (int)std::floor(u + ((a + 0.5) / K - 0.5) * blur), y = (int)std::floor(v + ((b + 0.5) / K - 0.5) * blur);
            if (x >= 0 && y >= 0 && x < N && y < N && m[y * N + x]) sum += 1;
        }
    return 1 - sum / (K * K);
}

// Sharpens rough corners (TL TR BR BL, pixels) by matching the known pattern. Returns the match score (1 = perfect).
static double refine(const Image& im, const uint8_t* modules, double c[8]) {
    const double step = 0.25, margin = 0.75;
    const int S = (int)((N + 2 * margin) / step);
    static thread_local double T[4096 * 4], V[4096 * 4], J[4096 * 4][8];
    if (S * S > 4096 * 4) return 0;
    for (int j = 0; j < S; j++)
        for (int i = 0; i < S; i++)
            T[j * S + i] = pattern(modules, -margin + (i + 0.5) * step, -margin + (j + 0.5) * step, 0.6);

    auto evaluate = [&](const double q[8], bool jac, double& a, double& b, double& ncc, int& n) -> double {
        double h[9], hp[8][9];
        squareToQuad(q, h);
        const double e = 0.05;
        if (jac) for (int k = 0; k < 8; k++) { double t[8]; memcpy(t, q, sizeof t); t[k] += e; squareToQuad(t, hp[k]); }
        double st = 0, sv = 0, stt = 0, svv = 0, stv = 0;
        n = 0;
        for (int j = 0; j < S; j++)
            for (int i = 0; i < S; i++) {
                int id = j * S + i;
                double u = (-margin + (i + 0.5) * step) / N, v = (-margin + (j + 0.5) * step) / N, x, y, I;
                project(h, u, v, x, y);
                if (!sample(im, x, y, I)) { V[id] = NAN; continue; }
                V[id] = I;
                if (jac) {
                    double l, r, up, dn;
                    if (!sample(im, x - 0.7, y, l) || !sample(im, x + 0.7, y, r) || !sample(im, x, y - 0.7, up) || !sample(im, x, y + 0.7, dn)) { V[id] = NAN; continue; }
                    double gx = (r - l) / 1.4, gy = (dn - up) / 1.4;
                    for (int k = 0; k < 8; k++) {
                        double xx, yy;
                        project(hp[k], u, v, xx, yy);
                        J[id][k] = (gx * (xx - x) + gy * (yy - y)) / e;
                    }
                }
                st += T[id]; sv += I; stt += T[id] * T[id]; svv += I * I; stv += T[id] * I; n++;
            }
        if (n < S * S * 3 / 4) { ncc = 0; return 1e300; }
        double ct = stt - st * st / n, cv = svv - sv * sv / n, cc = stv - st * sv / n;
        if (ct < 1e-9 || cv < 1e-9) { ncc = 0; return 1e300; }
        b = cc / ct; a = (sv - b * st) / n; ncc = cc / std::sqrt(ct * cv);
        double err = 0;
        for (int id = 0; id < S * S; id++) if (V[id] == V[id]) { double r = V[id] - a - b * T[id]; err += r * r; }
        return err / n;
    };

    double a = 0, b = 0, ncc = 0, lambda = 1e-3;
    int n = 0;
    double err = evaluate(c, true, a, b, ncc, n);
    if (err > 1e200) return 0;
    for (int it = 0; it < 25; it++) {
        double A[64] = {0}, g[8] = {0};
        for (int id = 0; id < S * S; id++) {
            if (V[id] != V[id]) continue;
            double r = V[id] - a - b * T[id];
            for (int p = 0; p < 8; p++) { g[p] -= J[id][p] * r; for (int q = p; q < 8; q++) A[p * 8 + q] += J[id][p] * J[id][q]; }
        }
        for (int p = 0; p < 8; p++) for (int q = 0; q < p; q++) A[p * 8 + q] = A[q * 8 + p];
        bool better = false;
        double moved = 0;
        for (int t = 0; t < 6 && !better; t++) {
            double M[64], d[8], q[8];
            memcpy(M, A, sizeof M); memcpy(d, g, sizeof d);
            for (int p = 0; p < 8; p++) M[p * 9] *= 1 + lambda;
            if (!solve(M, d, 8)) { lambda *= 10; continue; }
            moved = 0;
            for (int p = 0; p < 8; p++) { q[p] = c[p] + d[p]; moved = std::max(moved, std::fabs(d[p])); }
            double a2, b2, ncc2; int n2;
            double e2 = moved > 40 ? 1e300 : evaluate(q, false, a2, b2, ncc2, n2);
            if (e2 < err) { memcpy(c, q, sizeof q); lambda = std::max(lambda * 0.2, 1e-7); better = true; } else lambda *= 8;
        }
        err = evaluate(c, true, a, b, ncc, n);
        if (!better || moved < 0.003 || err > 1e200) break;
    }
    return b > 0 ? ncc : 0;
}

struct V3 { double x, y, z; };
static inline V3 operator+(V3 a, V3 b) { return {a.x + b.x, a.y + b.y, a.z + b.z}; }
static inline V3 operator-(V3 a, V3 b) { return {a.x - b.x, a.y - b.y, a.z - b.z}; }
static inline V3 operator*(V3 a, double s) { return {a.x * s, a.y * s, a.z * s}; }
static inline double dot(V3 a, V3 b) { return a.x * b.x + a.y * b.y + a.z * b.z; }
static inline V3 cross(V3 a, V3 b) { return {a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x}; }
static inline double len(V3 a) { return std::sqrt(dot(a, a)); }
static inline V3 norm(V3 a) { double l = len(a); return l > 1e-12 ? a * (1 / l) : V3{0, 0, 1}; }

// Camera: columns r,u,b are the camera's right, up and backward axes in the world; p its position. y is up in the world.
struct Camera { double fx, fy, cx, cy; V3 r, u, b, p; };

struct Pose { V3 pos, normal, top; double errorPx; int kind; };   // kind: 0 free, 1 on a wall, 2 lying flat

static double reproject(const Camera& cam, V3 right, V3 top, V3 pos, double size, const double c[8], double res[8]) {
    double h = size * 0.5, sum = 0;
    const double sx[4] = {-1, 1, 1, -1}, sy[4] = {1, 1, -1, -1};   // TL TR BR BL
    for (int i = 0; i < 4; i++) {
        V3 w = pos + right * (sx[i] * h) + top * (sy[i] * h) - cam.p;
        double z = -dot(w, cam.b);
        if (z < 0.02) { for (int k = 0; k < 8; k++) res[k] = 1e4; return 1e9; }
        res[2 * i] = cam.cx + cam.fx * dot(w, cam.r) / z - c[2 * i];
        res[2 * i + 1] = cam.cy - cam.fy * dot(w, cam.u) / z - c[2 * i + 1];
        sum += res[2 * i] * res[2 * i] + res[2 * i + 1] * res[2 * i + 1];
    }
    return sum;
}

// Orientation from parameters. kind 1: yaw + roll on a vertical wall. kind 2: spin on a horizontal surface. kind 0: wall + pitch.
static void axes(int kind, const double* a, V3& right, V3& top, V3& n) {
    if (kind == 2) {
        n = {0, 1, 0};
        top = {std::sin(a[0]), 0, std::cos(a[0])};
        right = cross(top, n);
        return;
    }
    double cp = kind == 0 ? std::cos(a[2]) : 1, sp = kind == 0 ? std::sin(a[2]) : 0;
    n = {std::sin(a[0]) * cp, sp, std::cos(a[0]) * cp};
    V3 t0 = {-std::sin(a[0]) * sp, cp, -std::cos(a[0]) * sp}, r0 = cross(t0, n);
    top = t0 * std::cos(a[1]) - r0 * std::sin(a[1]);
    right = r0 * std::cos(a[1]) + t0 * std::sin(a[1]);
}

static double fit(const Camera& cam, int kind, double* ang, V3& pos, double size, const double c[8]) {
    const int na = kind == 2 ? 1 : kind == 1 ? 2 : 3, np = na + 3;
    double lambda = 1e-3, res[8];
    V3 r, t, n;
    axes(kind, ang, r, t, n);
    double err = reproject(cam, r, t, pos, size, c, res);
    for (int it = 0; it < 40; it++) {
        double J[8][6], base[8];
        memcpy(base, res, sizeof base);
        for (int k = 0; k < np; k++) {
            double a2[3] = {ang[0], na > 1 ? ang[1] : 0, na > 2 ? ang[2] : 0};
            V3 p2 = pos;
            double e = k < na ? 1e-5 : 1e-6, rr[8];
            if (k < na) a2[k] += e; else if (k == na) p2.x += e; else if (k == na + 1) p2.y += e; else p2.z += e;
            axes(kind, a2, r, t, n);
            reproject(cam, r, t, p2, size, c, rr);
            for (int i = 0; i < 8; i++) J[i][k] = (rr[i] - base[i]) / e;
        }
        bool better = false;
        double gain = 0;
        for (int tr = 0; tr < 6 && !better; tr++) {
            double A[36] = {0}, g[6] = {0};
            for (int i = 0; i < 8; i++) for (int p = 0; p < np; p++) { g[p] -= J[i][p] * base[i]; for (int q = 0; q < np; q++) A[p * np + q] += J[i][p] * J[i][q]; }
            for (int p = 0; p < np; p++) A[p * np + p] *= 1 + lambda;
            if (!solve(A, g, np)) { lambda *= 10; continue; }
            double a2[3] = {ang[0], na > 1 ? ang[1] : 0, na > 2 ? ang[2] : 0};
            for (int k = 0; k < na; k++) a2[k] += g[k];
            V3 p2 = {pos.x + g[na], pos.y + g[na + 1], pos.z + g[na + 2]};
            axes(kind, a2, r, t, n);
            double rr[8], e2 = reproject(cam, r, t, p2, size, c, rr);
            if (e2 < err) { gain = err - e2; err = e2; pos = p2; for (int k = 0; k < na; k++) ang[k] = a2[k]; memcpy(res, rr, sizeof rr); lambda = std::max(lambda * 0.2, 1e-9); better = true; } else lambda *= 8;
        }
        if (!better || gain < 1e-10) break;
    }
    return err;
}

// Full pose of a printed code from its four image corners. Signs hang on walls or lie flat, and gravity is known very
// precisely, so a code that's close to vertical/horizontal is solved as exactly that.
static bool pose(const Camera& cam, const double c[8], double size, Pose& out) {
    double mx = 0, my = 0, per = 0;
    for (int i = 0; i < 4; i++) {
        mx += c[2 * i] / 4; my += c[2 * i + 1] / 4;
        int j = (i + 1) % 4;
        per += std::hypot(c[2 * j] - c[2 * i], c[2 * j + 1] - c[2 * i + 1]);
    }
    double z = cam.fx * size / std::max(per / 4, 1.0);
    V3 ray = cam.r * ((mx - cam.cx) / cam.fx) - cam.u * ((my - cam.cy) / cam.fy) - cam.b;
    V3 pos0 = cam.p + ray * z, toCam = norm(cam.p - pos0);
    V3 ptop = {0, 0, 0};   // image direction of the code's top, in the world (for the starting roll)
    {
        double dx = (c[0] + c[2] - c[4] - c[6]), dy = (c[1] + c[3] - c[5] - c[7]);
        ptop = norm(cam.r * dx - cam.u * dy);
    }
    double yaw0 = std::atan2(toCam.x, toCam.z), pitch0 = std::asin(std::max(-1.0, std::min(1.0, toCam.y)));

    double best = 1e300, bang[3] = {0, 0, 0}, bestFlat = 1e300, fang[1] = {0}, bestWall = 1e300, wang[2] = {0, 0};
    V3 bpos = pos0, fpos = pos0, wpos = pos0;
    for (int i = -2; i <= 2; i++) {
        for (int k = -1; k <= 1; k++) {
            double a[3] = {yaw0 + i * 0.45, 0, pitch0 + k * 0.6};
            V3 r, t, n, p = pos0;
            axes(0, a, r, t, n);
            a[1] = std::atan2(-dot(ptop, r), dot(ptop, t));
            double e = fit(cam, 0, a, p, size, c);
            axes(0, a, r, t, n);
            if (e < best && dot(n, cam.p - p) > 0) { best = e; memcpy(bang, a, sizeof a); bpos = p; }
        }
        double a[2] = {yaw0 + i * 0.45, 0};
        V3 r, t, n, p = pos0;
        axes(1, a, r, t, n);
        a[1] = std::atan2(-dot(ptop, r), dot(ptop, t));
        double e = fit(cam, 1, a, p, size, c);
        axes(1, a, r, t, n);
        if (e < bestWall && dot(n, cam.p - p) > 0) { bestWall = e; memcpy(wang, a, sizeof a); wpos = p; }
    }
    if (toCam.y > 0.1) {
        for (int i = 0; i < 4; i++) {
            double a[1] = {std::atan2(ptop.x, ptop.z) + i * M_PI / 2};
            V3 p = pos0;
            double e = fit(cam, 2, a, p, size, c);
            if (e < bestFlat) { bestFlat = e; fang[0] = a[0]; fpos = p; }
        }
    }
    if (best > 1e200 && bestWall > 1e200 && bestFlat > 1e200) return false;

    // Use the wall / flat answer unless it explains the image clearly worse than a tilted one would.
    double rmsFree = std::sqrt(best / 8), rmsWall = std::sqrt(bestWall / 8), rmsFlat = std::sqrt(bestFlat / 8);
    double allow = rmsFree + 0.35 + per / 4 * 0.012;
    V3 r, t, n;
    if (rmsWall <= rmsFlat && rmsWall < allow) { axes(1, wang, r, t, n); out = {wpos, n, t, rmsWall, 1}; }
    else if (rmsFlat < allow) { axes(2, fang, r, t, n); out = {fpos, n, t, rmsFlat, 2}; }
    else { axes(0, bang, r, t, n); out = {bpos, n, t, rmsFree, 0}; }
    return out.errorPx < 3 + per / 4 * 0.02;
}

}  // namespace labqr
