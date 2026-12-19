#if YX_GAME
using System;
using EnemyBoard.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Yx.ModSdk;
using Yx.ModSdk.Unity;
using Yx.Shared;

namespace EnemyBoard.Game
{
    public enum SidebarButtonStyle
    {
        Primary,
        Secondary,
        TabActive,
        TabInactive,
        DangerAction,
        Close
    }

    /// <summary>
    /// 图三 v0.3 古风暗墨风格主题与单次采图器：
    ///   - EnsureHarvestedOnce() 严格只扫描场景 1 次，永不重复全树遍历；
    ///   - CreateLabel 采用单层左上锚点直建 TextMeshProUGUI（绕开 UiKit.Label 的双层拉伸包装，根治动态 resize 偏移/重叠）。
    /// </summary>
    public sealed class SidebarTheme
    {
        public static readonly Color WindowBg = new Color(0.088f, 0.110f, 0.130f, 0.96f);
        public static readonly Color HeaderBg = new Color(0.145f, 0.118f, 0.088f, 0.98f);
        public static readonly Color SubBarBg = new Color(0.068f, 0.086f, 0.104f, 0.96f);
        public static readonly Color SummaryBg = new Color(0.120f, 0.098f, 0.072f, 0.96f);
        public static readonly Color SectionBg = new Color(0.078f, 0.098f, 0.114f, 0.95f);
        public static readonly Color TrayBg = new Color(0.056f, 0.072f, 0.086f, 0.96f);
        public static readonly Color RoundBarBg = new Color(0.044f, 0.058f, 0.070f, 0.98f);
        public static readonly Color InputBg = new Color(0.040f, 0.052f, 0.066f, 1.0f);
        public static readonly Color AntiqueGold = new Color(0.95f, 0.82f, 0.52f, 1.0f);
        public static readonly Color BorderGold = new Color(0.68f, 0.54f, 0.32f, 0.84f);
        public static readonly Color DividerBronze = new Color(0.56f, 0.45f, 0.28f, 0.48f);
        public static readonly Color TextParchment = new Color(0.95f, 0.93f, 0.87f, 1.0f);
        public static readonly Color TextMuted = new Color(0.70f, 0.76f, 0.81f, 1.0f);
        public static readonly Color TextStatCyan = new Color(0.74f, 0.88f, 0.92f, 1.0f);
        public static readonly Color DangerText = new Color(1.0f, 0.50f, 0.48f, 1.0f);
        public static readonly Color DangerBannerBg = new Color(0.42f, 0.10f, 0.11f, 0.96f);
        public static readonly Color TabNormalBg = new Color(0.16f, 0.13f, 0.09f, 0.96f);
        public static readonly Color TabAlertA = new Color(0.72f, 0.12f, 0.12f, 0.98f);
        public static readonly Color TabAlertB = new Color(0.96f, 0.28f, 0.20f, 1.0f);

        readonly UiKit _ui;
        bool _harvestedOnce;
        Sprite _windowSprite;
        Sprite _headerSprite;
        TMP_FontAsset _font;
        Material _fontMaterial;

        public SidebarTheme(UiKit ui)
        {
            _ui = ui;
        }

        public TMP_FontAsset Font
        {
            get
            {
                EnsureHarvestedOnce();
                if (_font != null) return _font;
                _font = Ui.FindFont();
                return _font;
            }
        }

        public void EnsureHarvestedOnce()
        {
            if (_harvestedOnce) return;
            _harvestedOnce = true;

            try
            {
                Canvas root = Ui.FindRootCanvas();
                if (root == null) return;

                TextMeshProUGUI[] tmps = root.GetComponentsInChildren<TextMeshProUGUI>(true);
                for (int i = 0; i < tmps.Length; i++)
                {
                    TextMeshProUGUI tmp = tmps[i];
                    if (tmp == null || tmp.font == null) continue;
                    string n = tmp.name;
                    if (n == "RoundLabel" || n == "TitleLabel")
                    {
                        _font = tmp.font;
                        _fontMaterial = tmp.fontSharedMaterial;
                        break;
                    }
                    if (_font == null)
                    {
                        _font = tmp.font;
                        _fontMaterial = tmp.fontSharedMaterial;
                    }
                }

                Image[] imgs = root.GetComponentsInChildren<Image>(true);
                for (int i = 0; i < imgs.Length; i++)
                {
                    Image img = imgs[i];
                    if (img == null || img.sprite == null) continue;
                    string n = img.name;
                    if (_windowSprite == null && n == "Window" && img.transform.parent != null && img.transform.parent.name == "ScoreboardPanel")
                    {
                        _windowSprite = img.sprite;
                    }
                    else if (_headerSprite == null && (n == "TitleBG" || n == "TtitleBG"))
                    {
                        _headerSprite = img.sprite;
                    }
                    if (_windowSprite != null && _headerSprite != null) break;
                }
            }
            catch (Exception)
            {
            }
        }

        public void ApplyWindowChrome(GameObject root)
        {
            if (root == null) return;
            EnsureHarvestedOnce();

            Image bg = root.GetComponent<Image>();
            if (bg != null)
            {
                if (_windowSprite != null)
                {
                    bg.sprite = _windowSprite;
                    bg.type = Image.Type.Sliced;
                    bg.color = new Color(0.24f, 0.30f, 0.34f, 0.98f);
                }
                else
                {
                    bg.color = WindowBg;
                }
            }

            GameObject border = CreateStretchChild(root.transform, "OuterGoldFrame", 0f, 0f, 0f, 0f);
            Image bImg = border.AddComponent<Image>();
            bImg.color = BorderGold;
            bImg.raycastTarget = false;
            border.transform.SetAsFirstSibling();

            GameObject inner = CreateStretchChild(root.transform, "InnerStoneSurface", 1.5f, 1.5f, -1.5f, -1.5f);
            Image iImg = inner.AddComponent<Image>();
            iImg.color = WindowBg;
            iImg.raycastTarget = false;
            inner.transform.SetSiblingIndex(1);
        }

        public void ApplyHeaderSurface(GameObject headerGo)
        {
            if (headerGo == null) return;
            EnsureHarvestedOnce();

            Image img = headerGo.GetComponent<Image>();
            if (img != null)
            {
                if (_headerSprite != null)
                {
                    img.sprite = _headerSprite;
                    img.type = Image.Type.Sliced;
                    img.color = new Color(0.84f, 0.72f, 0.56f, 0.98f);
                }
                else
                {
                    img.color = HeaderBg;
                }
            }

            GameObject veil = CreateStretchChild(headerGo.transform, "HeaderVeil", 0f, 0f, 0f, 0f);
            Image vImg = veil.AddComponent<Image>();
            vImg.color = new Color(0.06f, 0.05f, 0.04f, 0.44f);
            vImg.raycastTarget = false;
            veil.transform.SetAsFirstSibling();
        }

        public void AddHorizontalDivider(Transform parent, string name, float x, float y, float w)
        {
            GameObject go = CreateTopLeftChild(parent, name, x, y, w, 1.2f);
            Image img = go.AddComponent<Image>();
            img.color = DividerBronze;
            img.raycastTarget = false;
        }

        /// <summary>
        /// 单层左上锚点直建 TMP 标签（rectTransform 就是自身定位框，resize/move 绝对精确不偏移）。
        /// </summary>
        public TextMeshProUGUI CreateLabel(Transform parent, string name, string text, float x, float y, float w, float h, float fontSize, Color color, bool bold, TextAlignmentOptions align)
        {
            GameObject go = CreateTopLeftChild(parent, name, x, y, w, h);
            TextMeshProUGUI lbl = go.AddComponent<TextMeshProUGUI>();
            lbl.text = text ?? "";
            ApplyTextStyle(lbl, fontSize, color, bold, align, false);
            return lbl;
        }

        public void ApplyTextStyle(TextMeshProUGUI lbl, float fontSize, Color color, bool bold, TextAlignmentOptions align, bool wrap)
        {
            if (lbl == null) return;
            TMP_FontAsset f = Font;
            if (f != null) lbl.font = f;
            if (_fontMaterial != null && f == _font) lbl.fontSharedMaterial = _fontMaterial;
            lbl.fontSize = fontSize;
            lbl.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
            lbl.color = color;
            lbl.alignment = align;
            lbl.enableWordWrapping = wrap;
            lbl.overflowMode = wrap ? TextOverflowModes.Overflow : TextOverflowModes.Ellipsis;
            lbl.raycastTarget = false;
        }

        public UiButton CreateButton(Transform parent, string name, string text, float x, float y, float w, float h, SidebarButtonStyle style, Action onClick, float fontSize)
        {
            UiButton btn = _ui.TextButton(parent, name, text ?? "", new Vector2(x, y), new Vector2(w, h), onClick);
            if (btn == null || btn.GameObject == null) return btn;

            Image img = btn.GameObject.GetComponent<Image>();
            Button uBtn = btn.GameObject.GetComponent<Button>();
            TextMeshProUGUI label = btn.GameObject.GetComponentInChildren<TextMeshProUGUI>();

            if (label != null)
            {
                ApplyTextStyle(label, fontSize, TextParchment, true, TextAlignmentOptions.Center, false);
                RectTransform rt = label.rectTransform;
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = new Vector2(2f, 1f);
                rt.offsetMax = new Vector2(-2f, -1f);
                label.margin = Vector4.zero;
                label.text = text ?? "";
            }

            ApplyButtonStyle(img, uBtn, label, style);
            return btn;
        }

        public void SetButtonStyle(UiButton btn, SidebarButtonStyle style)
        {
            if (btn == null || !btn.IsAlive || btn.GameObject == null) return;
            Image img = btn.GameObject.GetComponent<Image>();
            Button uBtn = btn.GameObject.GetComponent<Button>();
            TextMeshProUGUI label = btn.GameObject.GetComponentInChildren<TextMeshProUGUI>();
            ApplyButtonStyle(img, uBtn, label, style);
        }

        public UiInput CreateTextInput(Transform parent, string name, float x, float y, float w, float h, int maxLength, Action<string> onEndEdit, float fontSize)
        {
            UiInput input = _ui.TextInput(parent, name, new Vector2(x, y), new Vector2(w, h), maxLength, onEndEdit);
            if (parent == null) return input;
            Transform t = parent.Find(name);
            if (t == null) return input;

            Image bg = t.GetComponent<Image>();
            if (bg != null) bg.color = InputBg;

            TMP_InputField field = t.GetComponent<TMP_InputField>();
            if (field != null)
            {
                field.lineType = TMP_InputField.LineType.SingleLine;
                if (field.textComponent != null)
                {
                    TMP_FontAsset f = Font;
                    if (f != null) field.textComponent.font = f;
                    field.textComponent.fontSize = fontSize;
                    field.textComponent.color = TextParchment;
                    field.textComponent.alignment = TextAlignmentOptions.MidlineLeft;
                }
            }
            return input;
        }

        static void ApplyButtonStyle(Image img, Button uBtn, TextMeshProUGUI label, SidebarButtonStyle style)
        {
            if (img == null || uBtn == null) return;
            ColorBlock cb = uBtn.colors;
            cb.colorMultiplier = 1f;
            cb.fadeDuration = 0.05f;
            img.sprite = null;

            if (style == SidebarButtonStyle.Primary)
            {
                img.color = new Color(0.56f, 0.40f, 0.16f, 0.98f);
                cb.normalColor = img.color;
                cb.highlightedColor = new Color(0.68f, 0.50f, 0.22f, 1f);
                cb.pressedColor = new Color(0.42f, 0.30f, 0.12f, 1f);
                cb.disabledColor = new Color(0.28f, 0.24f, 0.18f, 0.55f);
                if (label != null) label.color = new Color(1f, 0.96f, 0.86f, 1f);
            }
            else if (style == SidebarButtonStyle.TabActive)
            {
                img.color = new Color(0.24f, 0.32f, 0.30f, 1f);
                cb.normalColor = img.color;
                cb.highlightedColor = new Color(0.30f, 0.40f, 0.37f, 1f);
                cb.pressedColor = new Color(0.18f, 0.24f, 0.22f, 1f);
                cb.disabledColor = new Color(0.15f, 0.18f, 0.20f, 0.55f);
                if (label != null) label.color = AntiqueGold;
            }
            else if (style == SidebarButtonStyle.TabInactive)
            {
                img.color = new Color(0.11f, 0.14f, 0.17f, 0.96f);
                cb.normalColor = img.color;
                cb.highlightedColor = new Color(0.17f, 0.21f, 0.25f, 1f);
                cb.pressedColor = new Color(0.08f, 0.10f, 0.13f, 1f);
                cb.disabledColor = new Color(0.09f, 0.11f, 0.13f, 0.5f);
                if (label != null) label.color = TextMuted;
            }
            else if (style == SidebarButtonStyle.DangerAction || style == SidebarButtonStyle.Close)
            {
                img.color = new Color(0.50f, 0.15f, 0.15f, 0.96f);
                cb.normalColor = img.color;
                cb.highlightedColor = new Color(0.66f, 0.20f, 0.20f, 1f);
                cb.pressedColor = new Color(0.38f, 0.11f, 0.11f, 1f);
                cb.disabledColor = new Color(0.28f, 0.15f, 0.15f, 0.55f);
                if (label != null) label.color = new Color(1f, 0.92f, 0.92f, 1f);
            }
            else
            {
                img.color = new Color(0.16f, 0.21f, 0.25f, 0.96f);
                cb.normalColor = img.color;
                cb.highlightedColor = new Color(0.22f, 0.28f, 0.33f, 1f);
                cb.pressedColor = new Color(0.11f, 0.15f, 0.18f, 1f);
                cb.disabledColor = new Color(0.13f, 0.16f, 0.18f, 0.55f);
                if (label != null) label.color = TextParchment;
            }

            uBtn.colors = cb;
        }

        public static GameObject CreateTopLeftChild(Transform parent, string name, float x, float y, float w, float h)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(w, h);
            return go;
        }

        public static GameObject CreateStretchChild(Transform parent, string name, float left, float bottom, float right, float top)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(right, top);
            return go;
        }
    }

    /// <summary>
    /// 固定在屏幕右侧边沿的古风暖木窄标签：点击开关对手牌谱窗口；命中危险牌时变红闪烁。
    /// </summary>
    public sealed class SidebarTab
    {
        const float TabWidth = 34f;
        const float TabHeight = 114f;
        const float AnchorY = 30f;

        readonly ModContext _ctx;
        readonly UiKit _ui;
        readonly SidebarTheme _theme;
        readonly Action _onClick;

        GameObject _root;
        RectTransform _rootRt;
        Image _bgImage;
        Image _borderImage;
        UiButton _button;
        TextMeshProUGUI _label;
        ISubscription _flashSub;

        bool _visible;
        bool _windowOpen;
        bool _alertActive;
        bool _flashEnabled = true;
        int _hitCount;

        public SidebarTab(ModContext ctx, Action onClick)
        {
            _ctx = ctx;
            _ui = new UiKit(ctx);
            _theme = new SidebarTheme(_ui);
            _onClick = onClick;
        }

        public void SetVisible(bool visible)
        {
            _visible = visible;
            if (!visible)
            {
                if (_root != null) _root.SetActive(false);
                StopFlashLoop();
                return;
            }

            EnsureBuilt();
            if (_root == null) return;
            _root.SetActive(true);
            RefreshVisual();
            SyncFlashLoop();
        }

        public bool ContainsScreenPoint(Vector2 screenPoint, Camera cam)
        {
            if (_root == null || !_root.activeInHierarchy || _rootRt == null) return false;
            return RectTransformUtility.RectangleContainsScreenPoint(_rootRt, screenPoint, cam);
        }

        public void SetWindowOpen(bool open)
        {
            _windowOpen = open;
            RefreshVisual();
            SyncFlashLoop();
        }

        public void SetAlert(bool active, int hitCount, bool allowFlash)
        {
            _alertActive = active;
            _hitCount = hitCount;
            _flashEnabled = allowFlash;
            RefreshVisual();
            SyncFlashLoop();
        }

        public void AcknowledgeFlash()
        {
            _flashEnabled = false;
            StopFlashLoop();
            RefreshVisual();
        }

        void EnsureBuilt()
        {
            if (_root != null) return;
            _ui.DestroyAll();

            var rightCenter = new Vector2(1f, 0.5f);
            _root = _ui.Panel("YxEnemyBoardTab", rightCenter, rightCenter, new Vector2(0f, AnchorY), new Vector2(TabWidth, TabHeight), SidebarTheme.TabNormalBg, true);
            if (_root == null) return;

            _rootRt = _root.GetComponent<RectTransform>();
            _bgImage = _root.GetComponent<Image>();

            GameObject leftEdge = SidebarTheme.CreateTopLeftChild(_root.transform, "AccentEdge", 0f, 0f, 3f, TabHeight);
            _borderImage = leftEdge.AddComponent<Image>();
            _borderImage.color = SidebarTheme.AntiqueGold;
            _borderImage.raycastTarget = false;

            _button = _theme.CreateButton(_root.transform, "TabBtn", "", 3f, 0f, TabWidth - 3f, TabHeight, SidebarButtonStyle.TabInactive, HandleClick, 14f);
            if (_button != null && _button.GameObject != null)
            {
                Image btnImg = _button.GameObject.GetComponent<Image>();
                if (btnImg != null) btnImg.color = new Color(0f, 0f, 0f, 0f);
                Button uBtn = _button.GameObject.GetComponent<Button>();
                if (uBtn != null)
                {
                    ColorBlock cb = uBtn.colors;
                    cb.normalColor = new Color(1f, 1f, 1f, 0f);
                    cb.highlightedColor = new Color(1f, 1f, 1f, 0.14f);
                    cb.pressedColor = new Color(1f, 1f, 1f, 0.24f);
                    uBtn.colors = cb;
                }
                _label = _button.GameObject.GetComponentInChildren<TextMeshProUGUI>();
                if (_label != null)
                {
                    _theme.ApplyTextStyle(_label, 14f, SidebarTheme.AntiqueGold, true, TextAlignmentOptions.Center, true);
                    _label.lineSpacing = -6f;
                }
            }
        }

        void HandleClick()
        {
            if (_onClick != null) _onClick();
        }

        void RefreshVisual()
        {
            if (_root == null) return;

            if (_label != null)
            {
                if (_windowOpen)
                {
                    _label.text = "收\n起";
                    _label.color = SidebarTheme.AntiqueGold;
                }
                else if (_alertActive)
                {
                    string countSuffix = _hitCount > 0 ? ("\n" + CardIdMath.IntText(_hitCount)) : "";
                    _label.text = "预\n警" + countSuffix;
                    _label.color = Color.white;
                }
                else
                {
                    _label.text = "对\n手\n牌\n谱";
                    _label.color = SidebarTheme.AntiqueGold;
                }
            }

            if (_bgImage != null)
            {
                _bgImage.color = _alertActive && !_windowOpen ? SidebarTheme.TabAlertA : SidebarTheme.TabNormalBg;
            }
            if (_borderImage != null)
            {
                _borderImage.color = _alertActive ? SidebarTheme.DangerText : SidebarTheme.AntiqueGold;
            }
        }

        void SyncFlashLoop()
        {
            bool shouldFlash = _visible && _alertActive && _flashEnabled && !_windowOpen && _root != null;
            if (shouldFlash)
            {
                if (_flashSub == null || !_flashSub.IsActive)
                {
                    _flashSub = _ctx.MainThread.EveryFrame(OnFlashTick);
                }
            }
            else
            {
                StopFlashLoop();
            }
        }

        void StopFlashLoop()
        {
            if (_flashSub != null)
            {
                _flashSub.Cancel();
                _flashSub = null;
            }
        }

        void OnFlashTick()
        {
            if (_root == null || !_visible || !_alertActive || !_flashEnabled || _windowOpen)
            {
                StopFlashLoop();
                return;
            }

            float wave = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 6.5f);
            if (_bgImage != null)
            {
                _bgImage.color = Color.Lerp(SidebarTheme.TabAlertA, SidebarTheme.TabAlertB, wave);
            }
            if (_borderImage != null)
            {
                _borderImage.color = Color.Lerp(SidebarTheme.DangerText, Color.white, wave);
            }
        }

        public void Destroy()
        {
            StopFlashLoop();
            _ui.DestroyAll();
            _root = null;
            _rootRt = null;
            _bgImage = null;
            _borderImage = null;
            _button = null;
            _label = null;
            _visible = false;
        }
    }
}
#endif
