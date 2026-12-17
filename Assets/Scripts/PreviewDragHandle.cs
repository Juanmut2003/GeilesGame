using UnityEngine;
using UnityEngine.EventSystems;

// Dragging across the inventory figure turns the cowboy around.
public class PreviewDragHandle : MonoBehaviour, IDragHandler
{
    public CharacterPreview preview;

    public void OnDrag(PointerEventData e)
    {
        if (preview != null) preview.Turn(-e.delta.x * 0.45f);
    }
}
