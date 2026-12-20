/// Selects a menu button on hover and remembers its position for navigation.
/// HandleMenuUI uses the saved button and index to recover focus after the pointer leaves.

using UnityEngine;
using UnityEngine.EventSystems;

public class SelectButton : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, ISelectHandler
{
    [SerializeField] private HandleMenuUI _handleMenuUI;

    public void OnPointerEnter(PointerEventData eventData)
    {
        eventData.selectedObject = gameObject;
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        eventData.selectedObject = null;
    }

    // Find this button in the menu's ordered list and save its position for keyboard navigation.
    public void OnSelect(BaseEventData eventData)
    {
        _handleMenuUI.LastSelectedButton = gameObject;

        for (int i = 0; i < _handleMenuUI.Buttons.Count; i++)
        {
            if (_handleMenuUI.Buttons[i] == gameObject)
            {
                _handleMenuUI.LastSelectedIndex = i;
                return;
            }
        }
    }
}