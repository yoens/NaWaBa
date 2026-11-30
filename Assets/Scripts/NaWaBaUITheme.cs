using TMPro;
using UnityEngine;

// Fonts and sprites of the shared UI (Resources/NaWaBaUITheme.asset, made by the menu
// "NaWaBa/UI 디자인 적용"). The pictures themselves come from NaWaBaUIArt; without this asset the
// in-game UI still draws its panels and buttons, only with Unity's default font.
public class NaWaBaUITheme : ScriptableObject
{
    [Tooltip("Font of the in-game screens (IMGUI). Must have Korean (NotoSansKR-Bold).")]
    public Font font;
    [Tooltip("TextMeshPro font of the menus (Korean dynamic font).")]
    public TMP_FontAsset tmpFont;
    [Tooltip("Same font with a dark outline, for text over the 3D view.")]
    public Material tmpOutlineMaterial;

    private static NaWaBaUITheme instance;
    private static bool looked;

    public static NaWaBaUITheme Instance
    {
        get
        {
            if (!looked || (instance == null && Application.isEditor))
            {
                looked = true;
                instance = Resources.Load<NaWaBaUITheme>("NaWaBaUITheme");
            }
            return instance;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        instance = null;
        looked = false;
    }
}
