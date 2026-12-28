// Stand-ins for uGUI (UnityEngine.UI / EventSystems) and the Input System package. Tests set the input state.
// Not shipped with the kit.
#pragma warning disable CS1591, CS0649
using System;
using System.Collections.Generic;
using FakeUnity;

namespace UnityEngine
{
    /// <summary>Unity draws a Graphic only when its object has one of these.</summary>
    public class CanvasRenderer : Component { }

    public class CanvasGroup : Behaviour
    {
        public float alpha { get; set; } = 1f;
        public bool interactable { get; set; } = true;
        public bool blocksRaycasts { get; set; } = true;
        public bool ignoreParentGroups { get; set; }
    }
}

namespace UnityEngine.EventSystems
{
    public abstract class UIBehaviour : MonoBehaviour { protected virtual void Start() { } protected virtual void OnDestroy() { } }
    public interface IEventSystemHandler { }
    public interface IPointerDownHandler : IEventSystemHandler { void OnPointerDown(PointerEventData eventData); }
    public interface IPointerUpHandler : IEventSystemHandler { void OnPointerUp(PointerEventData eventData); }
    public interface IPointerClickHandler : IEventSystemHandler { void OnPointerClick(PointerEventData eventData); }
    public interface IPointerEnterHandler : IEventSystemHandler { void OnPointerEnter(PointerEventData eventData); }
    public interface IPointerExitHandler : IEventSystemHandler { void OnPointerExit(PointerEventData eventData); }
    public interface ISelectHandler : IEventSystemHandler { void OnSelect(BaseEventData eventData); }
    public interface IDeselectHandler : IEventSystemHandler { void OnDeselect(BaseEventData eventData); }
    public interface IDragHandler : IEventSystemHandler { void OnDrag(PointerEventData eventData); }
    public interface IInitializePotentialDragHandler : IEventSystemHandler { void OnInitializePotentialDrag(PointerEventData eventData); }

    public struct RaycastResult
    {
        GameObject m_GameObject;
        public GameObject gameObject { readonly get => m_GameObject; set => m_GameObject = value; }
    }

    public abstract class AbstractEventData { }
    public class BaseEventData : AbstractEventData { public BaseEventData(EventSystem eventSystem) { } }
    public class PointerEventData : BaseEventData
    {
        public PointerEventData(EventSystem eventSystem) : base(eventSystem) { }
        public Vector2 position { get; set; }
        public Vector2 delta { get; set; }
        public bool useDragThreshold { get; set; } = true;
        public int pointerId { get; set; }
    }

    public class EventSystem : UIBehaviour
    {
        public static EventSystem current { get; set; }
        /// <summary>Test hook: screen rectangles (x, y, width, height in pixels) covered by touchable UI.</summary>
        public static readonly List<Rect> s_uiAreas = new List<Rect>();
        static EventSystem() { Sim.OnReset(() => { current = null; s_uiAreas.Clear(); }); }
        void OnEnable() { if (current == null) current = this; }
        void OnDisable() { if (current == this) current = null; }

        public void RaycastAll(PointerEventData eventData, List<RaycastResult> raycastResults)
        {
            raycastResults.Clear();
            foreach (Rect r in s_uiAreas)
                if (eventData.position.x >= r.x && eventData.position.x <= r.x + r.width && eventData.position.y >= r.y && eventData.position.y <= r.y + r.height)
                    raycastResults.Add(new RaycastResult { gameObject = gameObject });
        }
    }

    public abstract class BaseInputModule : UIBehaviour { }
    public abstract class BaseRaycaster : UIBehaviour { }
}

namespace UnityEngine.UI
{
    public abstract class Graphic : EventSystems.UIBehaviour
    {
        public virtual Color color { get; set; } = Color.white;
        public virtual bool raycastTarget { get; set; } = true;
        public virtual Texture mainTexture => null;
        public virtual Material material { get; set; }
        public int DirtyCount { get; private set; }
        public void SetVerticesDirty() => DirtyCount++;
        protected virtual void OnPopulateMesh(VertexHelper vh) => vh.Clear();
        /// <summary>Test only: build the mesh now, as the canvas would before drawing.</summary>
        public VertexHelper Populate(VertexHelper vh) { OnPopulateMesh(vh); return vh; }
        protected virtual void OnEnable() { }
        protected virtual void OnDisable() { }
    }
    public abstract class MaskableGraphic : Graphic { }
    public class VertexHelper
    {
        public readonly System.Collections.Generic.List<Vector3> Positions = new System.Collections.Generic.List<Vector3>(4096);
        public int Indices { get; private set; }
        public int currentVertCount => Positions.Count;
        public void Clear() { Positions.Clear(); Indices = 0; }
        public void AddVert(Vector3 position, Color32 color, Vector4 uv0) => Positions.Add(position);
        public void AddTriangle(int a, int b, int c) => Indices += 3;
    }
    public class Image : MaskableGraphic
    {
        public enum Type { Simple, Sliced, Tiled, Filled }
        public Sprite sprite { get; set; }
        public Type type { get; set; }
    }
    public class RawImage : MaskableGraphic { public Texture texture { get; set; } }
    public class Text : MaskableGraphic
    {
        public string text { get; set; } = "";
        public Font font { get; set; }
        public int fontSize { get; set; } = 14;
        public FontStyle fontStyle { get; set; }
        public TextAnchor alignment { get; set; } = TextAnchor.UpperLeft;
        public bool supportRichText { get; set; } = true;
        public HorizontalWrapMode horizontalOverflow { get; set; }
        public VerticalWrapMode verticalOverflow { get; set; }
        public float lineSpacing { get; set; } = 1f;
        public bool resizeTextForBestFit { get; set; }
        public int resizeTextMinSize { get; set; } = 10;
        public int resizeTextMaxSize { get; set; } = 40;
    }

    public class CanvasScaler : EventSystems.UIBehaviour
    {
        public enum ScaleMode { ConstantPixelSize, ScaleWithScreenSize, ConstantPhysicalSize }
        public ScaleMode uiScaleMode { get; set; }
        public Vector2 referenceResolution { get; set; } = new Vector2(800f, 600f);
        public float matchWidthOrHeight { get; set; }
        public enum ScreenMatchMode { MatchWidthOrHeight, Expand, Shrink }
        public ScreenMatchMode screenMatchMode { get; set; }
    }
    public class GraphicRaycaster : EventSystems.BaseRaycaster { }
}

namespace UnityEngine.InputSystem.Utilities
{
    public struct ReadOnlyArray<TValue>
    {
        internal TValue[] m_Array;
        internal ReadOnlyArray(TValue[] array) { m_Array = array; }
        public readonly int Count => m_Array != null ? m_Array.Length : 0;
        public readonly TValue this[int index] => m_Array[index];
    }
}

namespace UnityEngine.InputSystem
{
    public abstract class InputControl { }
    public abstract class InputControl<TValue> : InputControl where TValue : struct
    {
        internal TValue m_Value;
        public TValue ReadValue() => m_Value;
    }

    public enum TouchPhase { None, Began, Moved, Ended, Canceled, Stationary }

    public class InputDevice : InputControl { }

    public class Keyboard : InputDevice
    {
        internal static Keyboard s_current = new Keyboard();
        public static Keyboard current => s_current;
        readonly Dictionary<string, Controls.KeyControl> _keys = new Dictionary<string, Controls.KeyControl>();
        internal Controls.KeyControl Key(string name)
        {
            if (!_keys.TryGetValue(name, out Controls.KeyControl key)) { key = new Controls.KeyControl(); _keys[name] = key; }
            return key;
        }
        internal IEnumerable<Controls.KeyControl> AllKeys => _keys.Values;
        public Controls.KeyControl wKey => Key("w");
        public Controls.KeyControl aKey => Key("a");
        public Controls.KeyControl sKey => Key("s");
        public Controls.KeyControl dKey => Key("d");
        public Controls.KeyControl eKey => Key("e");
        public Controls.KeyControl vKey => Key("v");
        public Controls.KeyControl qKey => Key("q");
        public Controls.KeyControl tabKey => Key("tab");
        public Controls.KeyControl escapeKey => Key("escape");
        public Controls.KeyControl enterKey => Key("enter");
        public Controls.KeyControl tKey => Key("t");
        public Controls.KeyControl spaceKey => Key("space");
        public Controls.KeyControl leftShiftKey => Key("leftshift");
        public Controls.KeyControl rightShiftKey => Key("rightshift");
        public Controls.KeyControl f1Key => Key("f1");
        public Controls.KeyControl f12Key => Key("f12");
        public Controls.KeyControl upArrowKey => Key("up");
        public Controls.KeyControl downArrowKey => Key("down");
        public Controls.KeyControl leftArrowKey => Key("left");
        public Controls.KeyControl rightArrowKey => Key("right");
        public Controls.KeyControl digit1Key => Key("1");
        public Controls.KeyControl digit2Key => Key("2");
        public Controls.KeyControl digit3Key => Key("3");
        public Controls.KeyControl digit4Key => Key("4");
        public Controls.KeyControl digit5Key => Key("5");
        public Controls.KeyControl digit6Key => Key("6");
        public Controls.KeyControl digit7Key => Key("7");
        public Controls.KeyControl digit8Key => Key("8");
        public Controls.KeyControl digit9Key => Key("9");
        public Controls.KeyControl digit0Key => Key("0");
    }

    public class Pointer : InputDevice
    {
        public Controls.Vector2Control position { get; protected set; } = new Controls.Vector2Control();
        public Controls.DeltaControl delta { get; protected set; } = new Controls.DeltaControl();
    }

    public class Mouse : Pointer
    {
        internal static Mouse s_current = new Mouse();
        public static Mouse current => s_current;
        public Controls.ButtonControl leftButton { get; protected set; } = new Controls.ButtonControl();
        public Controls.DeltaControl scroll { get; protected set; } = new Controls.DeltaControl();
    }

    /// <summary>Test scaffolding: set keys, mouse and touches for the coming frame.</summary>
    public static class FakeInput
    {
        public static readonly List<EnhancedTouch.Touch> Touches = new List<EnhancedTouch.Touch>();
        static FakeInput() { Sim.OnReset(Reset); }

        public static void Reset()
        {
            Keyboard.s_current = new Keyboard();
            Mouse.s_current = new Mouse();
            Gamepad.s_current = null;
            Touches.Clear();
            EnhancedTouch.EnhancedTouchSupport.s_enabledCount = 0;
        }

        public static void Press(Controls.ButtonControl button) { button.m_Pressed = true; button.m_PressedThisFrame = true; }
        public static void Release(Controls.ButtonControl button) { button.m_Pressed = false; button.m_ReleasedThisFrame = true; }
        public static void MouseDelta(Vector2 pixels) { Mouse.current.delta.m_Value = pixels; }

        /// <summary>One notch of the mouse wheel for the coming frame: positive is away from you (scroll up).</summary>
        public static void MouseScroll(float notches) { Mouse.current.scroll.m_Value = new Vector2(0f, notches * 120f); }

        /// <summary>Plug in a gamepad (null = unplug).</summary>
        public static Gamepad ConnectGamepad(bool connected = true) { Gamepad.s_current = connected ? new Gamepad() : null; return Gamepad.s_current; }

        public static void Touch(int id, TouchPhase phase, Vector2 position, Vector2 delta)
            => Touches.Add(new EnhancedTouch.Touch { m_Id = id, m_Phase = phase, m_Position = position, m_Delta = delta });

        internal static void EndFrame()
        {
            foreach (Controls.KeyControl key in Keyboard.current.AllKeys) { key.m_PressedThisFrame = false; key.m_ReleasedThisFrame = false; }
            Mouse.current.leftButton.m_PressedThisFrame = false;
            Mouse.current.leftButton.m_ReleasedThisFrame = false;
            Gamepad pad = Gamepad.current;
            if (pad != null)
                foreach (Controls.ButtonControl b in new[] { pad.dpad.up, pad.dpad.down, pad.dpad.left, pad.dpad.right, pad.buttonSouth, pad.buttonEast, pad.startButton })
                { b.m_PressedThisFrame = false; b.m_ReleasedThisFrame = false; }
            Mouse.current.delta.m_Value = Vector2.zero;
            Mouse.current.scroll.m_Value = Vector2.zero;
            Touches.Clear();
        }
    }
}

namespace UnityEngine.InputSystem.Controls
{
    public class ButtonControl : InputControl<float>
    {
        internal bool m_Pressed, m_PressedThisFrame, m_ReleasedThisFrame;
        public bool isPressed => m_Pressed;
        public bool wasPressedThisFrame => m_PressedThisFrame;
        public bool wasReleasedThisFrame => m_ReleasedThisFrame;
    }
    public class KeyControl : ButtonControl { }
    public class Vector2Control : InputControl<Vector2> { }
    public class DeltaControl : Vector2Control { }
    public class DpadControl : Vector2Control
    {
        public ButtonControl up { get; } = new ButtonControl();
        public ButtonControl down { get; } = new ButtonControl();
        public ButtonControl left { get; } = new ButtonControl();
        public ButtonControl right { get; } = new ButtonControl();
    }
}

namespace UnityEngine.InputSystem.EnhancedTouch
{
    public static class EnhancedTouchSupport
    {
        internal static int s_enabledCount;
        public static bool enabled => s_enabledCount > 0;
        public static void Enable() { s_enabledCount++; }
        public static void Disable() { if (s_enabledCount > 0) s_enabledCount--; }
    }

    public struct Touch
    {
        internal int m_Id; internal UnityEngine.InputSystem.TouchPhase m_Phase; internal Vector2 m_Position, m_Delta;
        public static Utilities.ReadOnlyArray<Touch> activeTouches
        {
            get
            {
                if (!EnhancedTouchSupport.enabled) throw new InvalidOperationException("EnhancedTouch API is not enabled; call EnhancedTouchSupport.Enable()"); // as the real Input System does
                return new Utilities.ReadOnlyArray<Touch>(FakeInput.Touches.ToArray());
            }
        }
        public readonly int touchId => m_Id;
        public readonly UnityEngine.InputSystem.TouchPhase phase => m_Phase;
        public readonly Vector2 screenPosition => m_Position;
        public readonly Vector2 delta => m_Delta;
    }
}

namespace UnityEngine.InputSystem.UI
{
    public class InputSystemUIInputModule : UnityEngine.EventSystems.BaseInputModule { }
}

namespace UnityEngine
{
    public struct Color32
    {
        public byte r, g, b, a;
        public Color32(byte r, byte g, byte b, byte a) { this.r = r; this.g = g; this.b = b; this.a = a; }
        public static implicit operator Color32(Color c) => new Color32 { r = B(c.r), g = B(c.g), b = B(c.b), a = B(c.a) };
        static byte B(float v) => (byte)(Mathf.Clamp01(v) * 255f + 0.5f);
    }
}
