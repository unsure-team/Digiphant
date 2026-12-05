using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Picks a quality level for this scene while it plays (by default the lighter "Laptop" level, for MacBook Air
/// class machines) and lets the toggle key switch to the full "PC" level and back to compare. The level the
/// project was on is restored when the scene ends, so other scenes keep their own look.
/// </summary>
public sealed class QualityModeSwitch : MonoBehaviour
{
    public string preferredLevel = "Laptop";
    public string alternateLevel = "PC";
    public Key toggleKey = Key.F8;

    public string CurrentLevel => QualitySettings.names[QualitySettings.GetQualityLevel()];

    int originalLevel = -1;
    float noticeUntil = float.NegativeInfinity;
    GUIStyle noticeStyle;

    void Awake()
    {
        originalLevel = QualitySettings.GetQualityLevel();
        Set(preferredLevel);
    }

    void Update()
    {
        var keyboard = Application.isFocused ? Keyboard.current : null;
        if (keyboard == null || toggleKey == Key.None || !keyboard[toggleKey].wasPressedThisFrame) return;
        Set(CurrentLevel == preferredLevel ? alternateLevel : preferredLevel);
        noticeUntil = Time.realtimeSinceStartup + 2.5f;
    }

    void OnDestroy()
    {
        if (originalLevel >= 0 && originalLevel != QualitySettings.GetQualityLevel())
            QualitySettings.SetQualityLevel(originalLevel, true);
    }

    static void Set(string level)
    {
        int index = System.Array.IndexOf(QualitySettings.names, level);
        if (index >= 0 && index != QualitySettings.GetQualityLevel()) QualitySettings.SetQualityLevel(index, true);
    }

    void OnGUI()
    {
        if (Time.realtimeSinceStartup > noticeUntil) return;
        noticeStyle ??= new GUIStyle(GUI.skin.box) { alignment = TextAnchor.MiddleCenter };
        noticeStyle.fontSize = Mathf.Max(14, Mathf.RoundToInt(Screen.height / 36f));
        string text = $"Quality: {CurrentLevel}  ({toggleKey} to switch)";
        Vector2 size = noticeStyle.CalcSize(new GUIContent(text)) + new Vector2(noticeStyle.fontSize, noticeStyle.fontSize * 0.5f);
        GUI.Box(new Rect((Screen.width - size.x) * 0.5f, Screen.height * 0.82f, size.x, size.y), text, noticeStyle);
    }
}
