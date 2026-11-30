using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Hover / click sounds of a uGUI button or toggle. NaWaBaAudio adds this to every Button and
// Toggle of a scene when it loads; it can also be put on one by hand. A button whose name has
// "Back" in it plays the back sound.
[DisallowMultipleComponent]
public class NaWaBaUISound : MonoBehaviour, IPointerEnterHandler, IPointerClickHandler, ISubmitHandler
{
    private Selectable selectable;

    private void Awake() => selectable = GetComponent<Selectable>();

    private bool Interactable => selectable == null || (selectable.IsInteractable() && selectable.isActiveAndEnabled);

    private NaWaBaSfx ClickSound =>
        name.IndexOf("back", System.StringComparison.OrdinalIgnoreCase) >= 0 ? NaWaBaSfx.UiBack : NaWaBaSfx.UiClick;

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (Interactable) NaWaBaAudio.Play(NaWaBaSfx.UiHover);
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (eventData.button != PointerEventData.InputButton.Left) return;
        NaWaBaAudio.Play(Interactable ? ClickSound : NaWaBaSfx.UiDeny);
    }

    public void OnSubmit(BaseEventData eventData)
    {
        NaWaBaAudio.Play(Interactable ? ClickSound : NaWaBaSfx.UiDeny);
    }
}
