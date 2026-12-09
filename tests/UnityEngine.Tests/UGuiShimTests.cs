using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Events;
using UnityEngine.UI;
using Xunit;

namespace UnityEngine.Tests
{
    /// <summary>Behavior of the UnityEngine.UI shim: the data the game sets and the events it fires.</summary>
    public class UGuiShimTests
    {
        [Fact]
        public void UnityEvent_InvokesListenersInOrder_AndRemoveStopsDelivery()
        {
            var log = new List<string>();
            UnityAction first = () => log.Add("first");
            UnityAction second = () => log.Add("second");
            var evt = new UnityEvent();

            evt.AddListener(first);
            evt.AddListener(second);
            evt.Invoke();
            evt.RemoveListener(first);
            evt.Invoke();

            Assert.Equal(new[] { "first", "second", "second" }, log);
        }

        [Fact]
        public void UnityEventT_PassesArgumentToEachListener()
        {
            var seen = new List<bool>();
            var evt = new UnityEvent<bool>();
            evt.AddListener(v => seen.Add(v));

            evt.Invoke(true);
            evt.RemoveAllListeners();
            evt.Invoke(false);

            Assert.Equal(new[] { true }, seen);
        }

        [Fact]
        public void Toggle_IsOn_FiresOnValueChangedOnlyOnChange()
        {
            var toggle = new Toggle();
            var values = new List<bool>();
            toggle.onValueChanged.AddListener(v => values.Add(v));

            toggle.isOn = true;
            toggle.isOn = true;
            toggle.isOn = false;

            Assert.Equal(new[] { true, false }, values);
            Assert.False(toggle.isOn);
        }

        [Fact]
        public void Toggle_PointerClick_FlipsStateOnlyWhenInteractable()
        {
            var toggle = new Toggle();

            toggle.OnPointerClick(null);
            Assert.True(toggle.isOn);

            toggle.interactable = false;
            toggle.OnPointerClick(null);
            Assert.True(toggle.isOn);
        }

        [Fact]
        public void Button_PointerClick_InvokesOnClickOnlyWhenInteractable()
        {
            var button = new Button();
            int clicks = 0;
            button.onClick.AddListener(() => clicks++);

            button.OnPointerClick(null);
            button.interactable = false;
            button.OnPointerClick(null);

            Assert.Equal(1, clicks);
        }

        [Fact]
        public void Button_ImplementsPointerClickHandler()
        {
            Assert.IsAssignableFrom<IPointerClickHandler>(new Button());
        }

        [Fact]
        public void ScrollRect_NormalizedPosition_FiresOnValueChangedWhenMoved()
        {
            var scroll = new ScrollRect();
            var positions = new List<Vector2>();
            scroll.onValueChanged.AddListener(p => positions.Add(p));

            scroll.verticalNormalizedPosition = 0.5f;
            scroll.verticalNormalizedPosition = 0.5f;

            Assert.Single(positions);
            Assert.Equal(0.5f, positions[0].y);
            Assert.Equal(0.5f, scroll.verticalNormalizedPosition);
        }

        [Fact]
        public void RectTransform_Rect_UsesSizeAndPivot()
        {
            var rt = new RectTransform
            {
                sizeDelta = new Vector2(200f, 100f),
                pivot = new Vector2(0f, 0f),
            };

            Rect r = rt.rect;

            Assert.Equal(0f, r.xMin);
            Assert.Equal(0f, r.yMin);
            Assert.Equal(200f, r.width);
            Assert.Equal(100f, r.height);
        }

        [Fact]
        public void RectTransform_SetSizeWithCurrentAnchors_ChangesOnlyTheRequestedAxis()
        {
            var rt = new RectTransform { sizeDelta = new Vector2(10f, 20f) };

            rt.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 55f);

            Assert.Equal(10f, rt.sizeDelta.x);
            Assert.Equal(55f, rt.sizeDelta.y);
        }

        [Fact]
        public void RectTransform_GetWorldCorners_FillsFourCorners_AndRejectsShortArray()
        {
            var rt = new RectTransform { sizeDelta = new Vector2(4f, 2f) };
            var corners = new Vector3[4];

            rt.GetWorldCorners(corners);

            Assert.Equal(new Vector3(-2f, -1f, 0f), corners[0]);
            Assert.Equal(new Vector3(2f, 1f, 0f), corners[2]);
            Assert.Throws<System.ArgumentException>(() => rt.GetWorldCorners(new Vector3[3]));
        }

        [Fact]
        public void Canvas_DefaultsToScreenSpaceOverlay()
        {
            var canvas = new Canvas();

            Assert.Equal(RenderMode.ScreenSpaceOverlay, canvas.renderMode);
            Assert.Equal(1f, canvas.scaleFactor);
        }

        [Fact]
        public void EventSystem_Queries_AreEmptyUntilInputDispatchLands()
        {
            var es = new EventSystem();
            var hits = new List<RaycastResult> { new RaycastResult() };

            es.RaycastAll(new PointerEventData(es), hits);

            Assert.Empty(hits);
            Assert.False(es.IsPointerOverGameObject());
            Assert.Null(es.currentSelectedGameObject);
        }

        [Fact]
        public void Image_WithoutSprite_HasNoPreferredSize_AndFullFill()
        {
            var image = new Image();

            Assert.Null(image.sprite);
            Assert.Equal(0f, image.preferredWidth);
            Assert.Equal(0f, image.preferredHeight);
            Assert.Equal(1f, image.fillAmount);
        }

        [Fact]
        public void Image_OverrideSprite_SetsSprite()
        {
            var image = new Image();
            var sprite = new Sprite();

            image.overrideSprite = sprite;

            Assert.Same(sprite, image.sprite);
        }

        [Fact]
        public void Graphic_CrossFadeAlpha_SetsAlphaOnly()
        {
            var text = new Text { text = "hello", fontSize = 14 };
            text.color = new Color(0.1f, 0.2f, 0.3f, 1f);

            text.CrossFadeAlpha(0.25f, 0.5f, ignoreTimeScale: true);

            Assert.Equal(0.1f, text.color.r);
            Assert.Equal(0.25f, text.color.a);
            Assert.Equal("hello", text.text);
            Assert.Equal(14, text.fontSize);
        }

        [Fact]
        public void Text_DefaultsToEmptyString()
        {
            var text = new Text();

            Assert.Equal(string.Empty, text.text);
            Assert.Equal(VerticalWrapMode.Truncate, text.verticalOverflow);
        }

        [Fact]
        public void CanvasScaler_StoresReferenceResolution()
        {
            var scaler = new CanvasScaler
            {
                referenceResolution = new Vector2(1920f, 1080f),
                referencePixelsPerUnit = 50f,
                uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize,
                screenMatchMode = CanvasScaler.ScreenMatchMode.Expand,
            };

            scaler.SetScaleFactor(2f);

            Assert.Equal(new Vector2(1920f, 1080f), scaler.referenceResolution);
            Assert.Equal(50f, scaler.referencePixelsPerUnit);
            Assert.Equal(CanvasScaler.ScaleMode.ScaleWithScreenSize, scaler.uiScaleMode);
            Assert.Equal(CanvasScaler.ScreenMatchMode.Expand, scaler.screenMatchMode);
            Assert.Equal(2f, scaler.scaleFactor);
        }

        [Fact]
        public void GridLayoutGroup_StoresCellSizeAndConstraint()
        {
            var grid = new GridLayoutGroup
            {
                cellSize = new Vector2(64f, 48f),
                constraint = GridLayoutGroup.Constraint.FixedColumnCount,
                constraintCount = 4,
            };

            Assert.Equal(new Vector2(64f, 48f), grid.cellSize);
            Assert.Equal(GridLayoutGroup.Constraint.FixedColumnCount, grid.constraint);
            Assert.Equal(4, grid.constraintCount);
        }

        [Fact]
        public void EventTrigger_EntryDefaults_AreClickAndEmptyEvent()
        {
            var entry = new EventTrigger.Entry();

            Assert.Equal(EventTriggerType.PointerClick, entry.eventID);
            Assert.NotNull(entry.callback);
        }

        [Fact]
        public void ColorBlock_HoldsPerStateColors()
        {
            var block = new ColorBlock { normalColor = Color.white, colorMultiplier = 1.5f };

            Assert.Equal(Color.white, block.normalColor);
            Assert.Equal(1.5f, block.colorMultiplier);
        }

        [Fact]
        public void ToggleAndButton_EventProperties_SupportGetAndSet()
        {
            var toggle = new Toggle();
            var customToggleEvent = new Toggle.ToggleEvent();
            toggle.onValueChanged = customToggleEvent;
            Assert.Same(customToggleEvent, toggle.onValueChanged);

            var button = new Button();
            var customClickEvent = new Button.ButtonClickedEvent();
            button.onClick = customClickEvent;
            Assert.Same(customClickEvent, button.onClick);
        }

        [Fact]
        public void EventSystem_Current_HasPublicSetter()
        {
            var prev = EventSystem.current;
            try
            {
                var es = new GameObject("ES").AddComponent<EventSystem>();
                EventSystem.current = es;
                Assert.Same(es, EventSystem.current);
            }
            finally
            {
                EventSystem.current = prev;
            }
        }

        [Fact]
        public void RectTransform_Anchors_DefaultAndStoreValues()
        {
            var rt = new GameObject("RT").AddComponent<RectTransform>();
            Assert.Equal(new Vector2(0f, 0f), rt.anchorMin);
            Assert.Equal(new Vector2(1f, 1f), rt.anchorMax);

            rt.anchorMin = new Vector2(0.25f, 0.25f);
            rt.anchorMax = new Vector2(0.75f, 0.75f);
            Assert.Equal(new Vector2(0.25f, 0.25f), rt.anchorMin);
            Assert.Equal(new Vector2(0.75f, 0.75f), rt.anchorMax);
        }

        [Fact]
        public void TextAndImage_StyleAndFillProperties_StoreValues()
        {
            var text = new GameObject("Txt").AddComponent<Text>();
            text.alignment = TextAnchor.MiddleCenter;
            text.fontStyle = FontStyle.Bold;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.lineSpacing = 1.25f;
            Assert.Equal(TextAnchor.MiddleCenter, text.alignment);
            Assert.Equal(FontStyle.Bold, text.fontStyle);
            Assert.Equal(HorizontalWrapMode.Overflow, text.horizontalOverflow);
            Assert.Equal(1.25f, text.lineSpacing);

            var image = new GameObject("Img").AddComponent<Image>();
            image.type = Image.Type.Filled;
            image.fillMethod = Image.FillMethod.Radial360;
            image.fillOrigin = 2;
            Assert.Equal(Image.Type.Filled, image.type);
            Assert.Equal(Image.FillMethod.Radial360, image.fillMethod);
            Assert.Equal(2, image.fillOrigin);
        }

        [Fact]
        public void PointerEventData_InputPropertiesAndUse_Work()
        {
            var go = new GameObject("Target");
            var data = new PointerEventData(null!)
            {
                button = PointerEventData.InputButton.Right,
                pointerPress = go,
                clickCount = 2,
                dragging = true,
            };

            Assert.Equal(PointerEventData.InputButton.Right, data.button);
            Assert.Same(go, data.pointerPress);
            Assert.Equal(2, data.clickCount);
            Assert.True(data.dragging);
            Assert.False(data.used);

            data.Use();
            Assert.True(data.used);
        }

        private sealed class ScalerSubclass : CanvasScaler
        {
            // Game subclasses read and write the uGUI reference fields directly; this compiles only if they are protected.
            public Vector2 ReadResolution() => m_ReferenceResolution;

            public float ReadPixelsPerUnit() => m_ReferencePixelsPerUnit;

            public void WriteResolution(Vector2 v) => m_ReferenceResolution = v;
        }

        [Fact]
        public void Toggle_OnValueChanged_IsPublicInstanceFieldOfToggleEvent()
        {
            System.Reflection.FieldInfo field = typeof(Toggle).GetField(
                "onValueChanged", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);

            Assert.NotNull(field);
            Assert.Equal(typeof(Toggle.ToggleEvent), field!.FieldType);
            Assert.Null(typeof(Toggle).GetProperty("onValueChanged"));
        }

        [Fact]
        public void Toggle_ToggleEvent_IsSerializableUnityEventOfBool()
        {
            Assert.Equal(typeof(UnityEvent<bool>), typeof(Toggle.ToggleEvent).BaseType);
            Assert.True(typeof(Toggle.ToggleEvent).IsDefined(typeof(System.SerializableAttribute), inherit: false));
        }

        [Fact]
        public void Toggle_OnValueChanged_IsNeverNullOnNewToggle()
        {
            var toggle = new Toggle();

            Assert.NotNull(toggle.onValueChanged);
            toggle.isOn = true;
            toggle.isOn = false;
        }

        [Fact]
        public void CanvasScaler_ReferenceFields_AreProtectedInstanceFieldsOfCorrectTypes()
        {
            const System.Reflection.BindingFlags flags =
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;

            System.Reflection.FieldInfo resolution = typeof(CanvasScaler).GetField("m_ReferenceResolution", flags);
            System.Reflection.FieldInfo ppu = typeof(CanvasScaler).GetField("m_ReferencePixelsPerUnit", flags);

            Assert.NotNull(resolution);
            Assert.True(resolution!.IsFamily);
            Assert.Equal(typeof(Vector2), resolution.FieldType);

            Assert.NotNull(ppu);
            Assert.True(ppu!.IsFamily);
            Assert.Equal(typeof(float), ppu.FieldType);
        }

        [Fact]
        public void CanvasScaler_ReferenceFields_AreReadableAndWritableFromSubclass()
        {
            var scaler = new ScalerSubclass();
            Assert.Equal(new Vector2(800f, 600f), scaler.ReadResolution());
            Assert.Equal(100f, scaler.ReadPixelsPerUnit());

            scaler.WriteResolution(new Vector2(1280f, 720f));
            Assert.Equal(new Vector2(1280f, 720f), scaler.referenceResolution);
        }
    }
}
