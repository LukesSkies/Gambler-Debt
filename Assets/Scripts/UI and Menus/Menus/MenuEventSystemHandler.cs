/// Keeps menu focus in sync as the player switches between pointer and navigation controls.
/// The EventSystem owns focus. This component remembers which selectable to restore after the pointer
/// leaves.

using System.Collections.Generic;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

public class MenuEventSystemHandler : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private List<Selectable> _selectables = new List<Selectable>();
    [SerializeField] private protected Selectable _firstSelected;

    [Header("Controls")]
    [SerializeField] private protected InputActionReference _navigationReferance;

    private protected Selectable _lastSelected;

    public virtual void Awake()
    {
        foreach (Selectable selectable in _selectables)
        {
            AddSelectionListeners(selectable);
        }
    }

    public virtual void OnEnable()
    {
        _navigationReferance.action.performed += OnNavigate;

        StartCoroutine(SelectAfterDelay());
    }

    public virtual void OnDisable()
    {
        _navigationReferance.action.performed -= OnNavigate;
    }

    // Wait for the menu to open before selecting a control.
    private protected IEnumerator SelectAfterDelay()
    {
        yield return null;
        EventSystem.current.SetSelectedGameObject(_firstSelected.gameObject);
    }

    // Register the callbacks for each menu item.
    protected virtual void AddSelectionListeners(Selectable selectable)
    {
        EventTrigger trigger = selectable.gameObject.GetComponent<EventTrigger>();
        if (trigger == null)
        {
            trigger = selectable.gameObject.AddComponent<EventTrigger>();
        }

        EventTrigger.Entry selectEntry = new EventTrigger.Entry
        {
            eventID = EventTriggerType.Select
        };
        selectEntry.callback.AddListener(OnSelect);
        trigger.triggers.Add(selectEntry);

        EventTrigger.Entry deselectEntry = new EventTrigger.Entry
        {
            eventID = EventTriggerType.Deselect
        };
        deselectEntry.callback.AddListener(OnDeselect);
        trigger.triggers.Add(deselectEntry);

        EventTrigger.Entry pointerEnterEntry = new EventTrigger.Entry
        {
            eventID = EventTriggerType.PointerEnter
        };
        pointerEnterEntry.callback.AddListener(OnPointerEnter);
        trigger.triggers.Add(pointerEnterEntry);

        EventTrigger.Entry pointerExitEntry = new EventTrigger.Entry
        {
            eventID = EventTriggerType.PointerExit
        };
        pointerExitEntry.callback.AddListener(OnPointerExit);
        trigger.triggers.Add(pointerExitEntry);
    }

    public void OnSelect(BaseEventData eventData)
    {
        _lastSelected = eventData.selectedObject.GetComponent<Selectable>();
    }

    public void OnDeselect(BaseEventData eventData)
    {
    }

    // POINTER AND NAVIGATION INPUT
    // Move menu focus to the selectable under the mouse.
    public void OnPointerEnter(BaseEventData eventData)
    {
        PointerEventData pointerEventData = eventData as PointerEventData;
        if (pointerEventData != null)
        {
            Selectable selectable = pointerEventData.pointerEnter.GetComponentInParent<Selectable>();
            if (selectable == null)
            {
                selectable = pointerEventData.pointerEnter.GetComponentInChildren<Selectable>();
            }
            pointerEventData.selectedObject = selectable.gameObject;
        }
    }

    public void OnPointerExit(BaseEventData eventData)
    {
        PointerEventData pointerEventData = eventData as PointerEventData;
        if (pointerEventData != null)
        {
            pointerEventData.selectedObject = null;
        }
    }

    // Restore the last selection when navigation resumes without a focused control.
    protected private virtual void OnNavigate(InputAction.CallbackContext context)
    {
        if (EventSystem.current.currentSelectedGameObject == null && _lastSelected != null)
        {
            EventSystem.current.SetSelectedGameObject(_lastSelected.gameObject);
        }
    }
}