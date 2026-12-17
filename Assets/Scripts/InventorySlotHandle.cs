using UnityEngine;
using UnityEngine.EventSystems;

// Forwards pointer events of one inventory slot to the HUD.
public class InventorySlotHandle : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler,
    IBeginDragHandler, IDragHandler, IEndDragHandler, IDropHandler
{
    public GameHUD hud;
    public int index;

    public void OnPointerEnter(PointerEventData e) => hud.SlotHover(index, true);
    public void OnPointerExit(PointerEventData e) => hud.SlotHover(index, false);

    public void OnPointerClick(PointerEventData e)
    {
        bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        hud.SlotClick(index, e.button == PointerEventData.InputButton.Right, shift);
    }

    public void OnBeginDrag(PointerEventData e)
    {
        if (e.button == PointerEventData.InputButton.Left) hud.SlotBeginDrag(index);
    }

    public void OnDrag(PointerEventData e) { }
    public void OnEndDrag(PointerEventData e) => hud.SlotEndDrag();
    public void OnDrop(PointerEventData e) => hud.SlotDrop(index);
}
