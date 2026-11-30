using TMPro;
using UnityEngine;

// A fixed text of a scene (button label, title) shown in the game's language. The key is the
// text in either language as listed in NaWaBaStrings. The menu "NaWaBa/UI 디자인 적용" adds this
// to scene texts it recognises; texts that code fills in (status, names) do not need it.
[DisallowMultipleComponent]
[RequireComponent(typeof(TMP_Text))]
public class LocalizedText : MonoBehaviour
{
    [SerializeField] private string key = "";

    private TMP_Text label;

    public string Key
    {
        get => key;
        set
        {
            key = value ?? "";
            Apply();
        }
    }

    private void OnEnable()
    {
        Loc.Changed += Apply;
        Apply();
    }

    private void OnDisable() => Loc.Changed -= Apply;

    private void Apply()
    {
        if (string.IsNullOrEmpty(key)) return;
        if (label == null) label = GetComponent<TMP_Text>();
        if (label != null) label.text = Loc.T(key);
    }
}
