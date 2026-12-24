using System;
using UnityEngine;
using UnityEngine.UI;

namespace HumanGhost.Gameplay.Presentation
{
    // 연출 시간표의 화면 층(Screen 트랙·위아래 띠·Text 트랙)을 그립니다. 무엇을 언제 얼마나 그릴지는 재생기가 데이터에서 계산해 넘깁니다.
    // 수명: 재생기가 생성자에서 만들고 Dispose에서 GameObject째 제거합니다. 씬을 넘기지 않으며 다른 화면을 찾거나 제거하지 않습니다.
    // 메모리: 그림 6개를 한 번 만들고 값이 바뀔 때만 Unity에 넘깁니다(프레임마다 할당 없음).
    public sealed class PresentationScreen : IDisposable
    {
        // 화면 배치 값입니다. 연출 내용(색·세기·시간·문구)은 데이터가 정하고, 여기서는 그릴 자리만 정합니다.
        // 화면 층 순서: HUD(200)·컷씬(230) 위, 텍스트박스(500)·서낭당(640)·일시정지(650)·로딩(1000)·팝업 아래.
        // 연출 색이 메뉴·대화 화면을 덮지 않고 게임 화면만 덮게 합니다.
        private const int _sortingOrder = 240;
        private const int _fontSize = 44;
        private static readonly Color32 _letterboxColor = new Color32(0, 0, 0, 255);
        private static readonly Color32 _textColor = new Color32(235, 228, 214, 255);
        private GameObject _root;
        private readonly Image _tint, _fade, _flash, _top, _bottom;
        private readonly Text _text;
        private Color32 _tintValue, _fadeValue, _flashValue;
        private int _letterboxSize = -1;
        private int _textId;

        public PresentationScreen(Font font)
        {
            if (font == null) throw new ArgumentNullException(nameof(font), "연출 문구에 쓸 글꼴이 필요합니다.");
            // 비활성 상태에서 모두 만들고 설정한 뒤 켭니다(프리팹 배치 원칙).
            _root = new GameObject("PresentationScreen");
            _root.SetActive(false);
            try
            {
                var canvas = _root.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = _sortingOrder;
                _tint = AddImage("Tint");
                _fade = AddImage("Fade");
                _flash = AddImage("Flash");
                _top = AddImage("LetterboxTop");
                _bottom = AddImage("LetterboxBottom");
                _top.color = _letterboxColor; _bottom.color = _letterboxColor;
                var label = new GameObject("Text");
                label.transform.SetParent(_root.transform, false);
                var rect = label.AddComponent<RectTransform>();
                // [정수화 미적용 이유] RectTransform 앵커(Unity UI 배치, 화면 비율)입니다. 문구 자리 표시에만 씁니다.
                rect.anchorMin = new Vector2(0f, 0.16f); rect.anchorMax = new Vector2(1f, 0.30f);
                rect.offsetMin = Vector2.zero; rect.offsetMax = Vector2.zero;
                _text = label.AddComponent<Text>();
                _text.font = font; _text.fontSize = _fontSize; _text.alignment = TextAnchor.MiddleCenter;
                _text.color = _textColor; _text.raycastTarget = false; _text.text = "";
                label.SetActive(false);
                Clear();
                _root.SetActive(true);
            }
            catch
            {
                UnityEngine.Object.Destroy(_root);
                _root = null;
                throw;
            }
        }

        private Image AddImage(string name)
        {
            var view = new GameObject(name);
            view.transform.SetParent(_root.transform, false);
            var rect = view.AddComponent<RectTransform>();
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = Vector2.zero; rect.offsetMax = Vector2.zero;
            var image = view.AddComponent<Image>();
            image.raycastTarget = false;
            image.enabled = false;
            return image;
        }

        // color의 알파(0~255)가 이미 세기를 반영한 값입니다. 0이면 그림을 끕니다.
        public void SetTint(Color32 color) => Apply(_tint, ref _tintValue, color);
        public void SetFade(Color32 color) => Apply(_fade, ref _fadeValue, color);
        public void SetFlash(Color32 color) => Apply(_flash, ref _flashValue, color);

        // size: 화면 높이 대비 위·아래 띠 각각의 높이(만분율, 0 = 없음).
        public void SetLetterbox(int size)
        {
            if (size < 0 || size > 10000) throw new ArgumentOutOfRangeException(nameof(size));
            if (size == _letterboxSize) return;
            _letterboxSize = size;
            bool visible = size > 0;
            _top.enabled = visible; _bottom.enabled = visible;
            if (!visible) return;
            // [정수화 미적용 이유] RectTransform 앵커는 Unity가 0~1 실수만 받습니다. 만분율 정수를 넘기는 순간에만 바꿉니다.
            float height = size / 10000f;
            _top.rectTransform.anchorMin = new Vector2(0f, 1f - height);
            _bottom.rectTransform.anchorMax = new Vector2(1f, height);
        }

        // textId가 바뀔 때만 문구를 바꿉니다. 0이면 숨깁니다. read는 바뀔 때만 호출됩니다(문자열 할당은 문구가 바뀔 때 한 번).
        public void SetText(int textId, Func<int, string> read)
        {
            if (textId == _textId) return;
            _textId = textId;
            _text.text = textId == 0 ? "" : read(textId);
            _text.gameObject.SetActive(textId != 0);
        }

        // 모든 화면 층을 끕니다. 연출이 어떻게 끝나든 재생기가 부릅니다.
        public void Clear()
        {
            SetTint(default); SetFade(default); SetFlash(default);
            SetLetterbox(0);
            _textId = -1;
            SetText(0, null);
        }

        private static void Apply(Image image, ref Color32 current, Color32 next)
        {
            if (current.r == next.r && current.g == next.g && current.b == next.b && current.a == next.a && image.enabled == (next.a > 0)) return;
            current = next;
            image.enabled = next.a > 0;
            if (next.a > 0) image.color = next;
        }

        public void Dispose()
        {
            GameObject root = _root;
            _root = null;
            if (root != null) UnityEngine.Object.Destroy(root);
        }
    }
}
