using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LabTour
{
    /// <summary>Small helpers for building uGUI screens in code (no prefabs to keep in sync).</summary>
    public static class UIKit
    {
        public static readonly Color Bg = new Color32(16, 18, 23, 255);
        public static readonly Color Card = new Color32(24, 27, 34, 255);
        public static readonly Color Card2 = new Color32(38, 43, 53, 255);
        public static readonly Color Card3 = new Color32(52, 58, 71, 255);
        public static readonly Color Gold = new Color32(179, 163, 105, 255);
        public static readonly Color Bright = new Color32(255, 196, 37, 255);
        public static readonly Color TextMain = new Color32(245, 246, 248, 255);
        public static readonly Color TextDim = new Color32(178, 185, 199, 255);
        public static readonly Color Dark = new Color32(14, 15, 18, 255);
        public static readonly Color Safety = new Color32(255, 190, 40, 255);
        public static readonly Color Good = new Color32(70, 170, 100, 255);
        public static readonly Color Danger = new Color32(196, 70, 62, 255);
        public static readonly Color Scrim = new Color(0f, 0f, 0f, 0.55f);

        static Sprite rounded, roundedSmall;

        public static Sprite Rounded => rounded != null ? rounded : (rounded = MakeRounded(96, 26));
        public static Sprite RoundedSmall => roundedSmall != null ? roundedSmall : (roundedSmall = MakeRounded(48, 12));

        static Sprite MakeRounded(int size, int radius)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                name = "LT Rounded"
            };
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float cx = Mathf.Clamp(x + 0.5f, radius, size - radius);
                    float cy = Mathf.Clamp(y + 0.5f, radius, size - radius);
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(cx, cy));
                    byte a = (byte)(Mathf.Clamp01(radius - d + 0.5f) * 255f);
                    px[y * size + x] = new Color32(255, 255, 255, a);
                }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect, new Vector4(radius, radius, radius, radius));
        }

        public static RectTransform Rt(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        public static Image Panel(Transform parent, Color c, string name = "Panel", bool roundedCorners = true, bool small = false)
        {
            var rt = Rt(name, parent);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = c;
            if (roundedCorners)
            {
                img.sprite = small ? RoundedSmall : Rounded;
                img.type = Image.Type.Sliced;
            }
            return img;
        }

        public static TextMeshProUGUI Label(Transform parent, string text, float size, Color color,
            FontStyles style = FontStyles.Normal, TextAlignmentOptions align = TextAlignmentOptions.TopLeft, string name = "Text")
        {
            var rt = Rt(name, parent);
            var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.fontStyle = style;
            t.alignment = align;
            t.textWrappingMode = TextWrappingModes.Normal;
            t.raycastTarget = false;
            t.richText = true;
            return t;
        }

        public static Button Btn(Transform parent, string label, Action onClick, Color? bg = null, Color? fg = null,
            float size = 28f, string name = null)
        {
            var img = Panel(parent, bg ?? Gold, name ?? "Button " + label);
            var b = img.gameObject.AddComponent<Button>();
            b.targetGraphic = img;
            var colors = b.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.08f, 1.08f, 1.08f, 1f);
            colors.pressedColor = new Color(0.78f, 0.78f, 0.78f, 1f);
            colors.selectedColor = Color.white;
            colors.disabledColor = new Color(1f, 1f, 1f, 0.35f);
            colors.fadeDuration = 0.06f;
            b.colors = colors;
            var t = Label(img.transform, label, size, fg ?? Dark, FontStyles.Bold, TextAlignmentOptions.Center, "Label");
            Stretch(t.rectTransform, 18, 8, 18, 8);
            if (onClick != null) b.onClick.AddListener(() => onClick());
            return b;
        }

        public static TextMeshProUGUI LabelOf(Button b) => b.GetComponentInChildren<TextMeshProUGUI>(true);

        public static void Stretch(RectTransform rt, float left = 0, float top = 0, float right = 0, float bottom = 0)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
        }

        public static void Place(RectTransform rt, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = pivot;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
        }

        public static VerticalLayoutGroup VStack(Component c, float spacing, int pad = 0, TextAnchor align = TextAnchor.UpperLeft)
        {
            if (!c.TryGetComponent<VerticalLayoutGroup>(out var g)) g = c.gameObject.AddComponent<VerticalLayoutGroup>();
            g.spacing = spacing;
            g.padding = new RectOffset(pad, pad, pad, pad);
            g.childAlignment = align;
            g.childControlWidth = true;
            g.childControlHeight = true;
            g.childForceExpandWidth = true;
            g.childForceExpandHeight = false;
            return g;
        }

        public static HorizontalLayoutGroup HStack(Component c, float spacing, int pad = 0, TextAnchor align = TextAnchor.MiddleLeft)
        {
            if (!c.TryGetComponent<HorizontalLayoutGroup>(out var g)) g = c.gameObject.AddComponent<HorizontalLayoutGroup>();
            g.spacing = spacing;
            g.padding = new RectOffset(pad, pad, pad, pad);
            g.childAlignment = align;
            g.childControlWidth = true;
            g.childControlHeight = true;
            g.childForceExpandWidth = false;
            g.childForceExpandHeight = false;
            return g;
        }

        public static LayoutElement LE(Component c, float prefH = -1, float prefW = -1, float flexW = -1, float flexH = -1, float minH = -1)
        {
            if (!c.TryGetComponent<LayoutElement>(out var le)) le = c.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = prefH;
            le.preferredWidth = prefW;
            le.flexibleWidth = flexW;
            le.flexibleHeight = flexH;
            le.minHeight = minH;
            return le;
        }

        /// <summary>Vertical scroll view. Returns the content transform (add children there).</summary>
        public static RectTransform Scroll(Transform parent, string name, float spacing = 14f, int pad = 0)
        {
            var root = Rt(name, parent);
            var sr = root.gameObject.AddComponent<ScrollRect>();
            var viewport = Rt("Viewport", root);
            Stretch(viewport);
            viewport.gameObject.AddComponent<RectMask2D>();
            var hit = viewport.gameObject.AddComponent<Image>();
            hit.color = new Color(0, 0, 0, 0);       // catches drags in empty space
            var content = Rt("Content", viewport);
            content.anchorMin = new Vector2(0, 1);
            content.anchorMax = new Vector2(1, 1);
            content.pivot = new Vector2(0.5f, 1);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = Vector2.zero;
            VStack(content, spacing, pad);
            var fit = content.gameObject.AddComponent<ContentSizeFitter>();
            fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            sr.viewport = viewport;
            sr.content = content;
            sr.horizontal = false;
            sr.vertical = true;
            sr.movementType = ScrollRect.MovementType.Elastic;
            sr.scrollSensitivity = 40f;
            sr.decelerationRate = 0.12f;
            return content;
        }

        public static void Clear(Transform t)
        {
            for (int i = t.childCount - 1; i >= 0; i--) UnityEngine.Object.Destroy(t.GetChild(i).gameObject);
        }

        public static RectTransform Spacer(Transform parent, float flex = 1f)
        {
            var s = Rt("Spacer", parent);
            LE(s, -1, -1, flex);
            return s;
        }
    }
}
