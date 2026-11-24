using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// Unity 6.6 UI Toolkit draws letter-spacing as (value x font size / 100) instead of in pixels, so tracking imported
/// from Figma comes out too tight on small text and too wide on big text. This rescales the letter-spacing of every
/// text element under the UIDocument once, so it renders at the pixel value the Figma design set.
/// It lives outside the Figma import folder, so pushing the design again from Figma doesn't remove it.
/// Remove it after upgrading to a Unity version where letter-spacing is in pixels.
/// </summary>
[RequireComponent(typeof(UIDocument))]
[ExecuteAlways] // Outside Play Mode it only restyles the Game view's UI, so the menu previews with the right spacing.
public sealed class FigmaTextSpacingFix : MonoBehaviour
{
    private const string FixedClass = "figma-spacing-fixed";

    private VisualElement root;

    private void OnEnable()
    {
#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            UnityEditor.EditorApplication.update -= EditModeApply;
            UnityEditor.EditorApplication.update += EditModeApply;
            return;
        }
#endif
        root = GetComponent<UIDocument>().rootVisualElement;
        if (root == null) return;
        // Resolved styles (including letter-spacing inherited from a parent) are ready once layout has run.
        root.RegisterCallback<GeometryChangedEvent>(OnFirstLayout);
    }

    private void OnDisable()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.update -= EditModeApply;
#endif
        root?.UnregisterCallback<GeometryChangedEvent>(OnFirstLayout);
    }

    // UIDocument rebuilds its tree whenever the UXML or USS changes outside Play Mode; Apply skips text already fixed.
    private void EditModeApply()
    {
        if (Application.isPlaying || !this) return;
        VisualElement current = GetComponent<UIDocument>()?.rootVisualElement;
        if (current?.panel == null || float.IsNaN(current.layout.width) || current.layout.width <= 0f) return;
        Apply(current);
    }

    private void OnFirstLayout(GeometryChangedEvent evt)
    {
        root.UnregisterCallback<GeometryChangedEvent>(OnFirstLayout);
        Apply(root);
    }

    /// <summary>Rescales letter-spacing on every text element under <paramref name="container"/> that has not been fixed yet.</summary>
    public static void Apply(VisualElement container)
    {
        container.Query<TextElement>().ForEach(text =>
        {
            if (text.ClassListContains(FixedClass)) return;
            float spacing = text.resolvedStyle.letterSpacing;
            float fontSize = text.resolvedStyle.fontSize;
            if (Mathf.Approximately(spacing, 0f) || fontSize <= 0f) return;
            text.style.letterSpacing = ToUnitySpacing(spacing, fontSize);
            // Unity also leaves the letter-spacing out after a space, where Figma adds it, so add it back between words.
            text.style.wordSpacing = ToUnitySpacing(spacing, fontSize);
            text.AddToClassList(FixedClass);
        });
    }

    /// <summary>The letter-spacing value to set so that Unity 6.6 draws <paramref name="pixels"/> of spacing.</summary>
    public static float ToUnitySpacing(float pixels, float fontSize) => pixels * 100f / fontSize;
}
