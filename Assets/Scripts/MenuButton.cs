#nullable enable

using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// Selects this button when the mouse moves onto it, so the mouse and keyboard share one highlight.
/// </summary>
public class MenuButton : MonoBehaviour, IPointerEnterHandler
{
    public void OnPointerEnter(PointerEventData eventData)
    {
        if (EventSystem.current != null)
        {
            EventSystem.current.SetSelectedGameObject(gameObject);
        }
    }
}
