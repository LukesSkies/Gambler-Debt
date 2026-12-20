/// Shows the slider's current value in its child text label.
/// The label must be a TextMeshPro child named Value. Connect the slider's value change event here.

using TMPro;
using UnityEngine;

public class ChangeTextOfValue : MonoBehaviour
{
    private TextMeshProUGUI _sliderText;

    private void Awake()
    {
        _sliderText = transform.Find("Value").GetComponent<TextMeshProUGUI>();
    }

    // Display the value sent by the slider without rounding it.
    public void OnSliderChange(float value)
    {
        _sliderText.text = value.ToString();
    }
}