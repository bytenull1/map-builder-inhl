using System;
using TMPro;
using UnityEngine;

namespace MapBuilder;

internal sealed class StationKeypad : MonoBehaviour
{
    private PinCodeTemp keypad = null!; // Bind runs under the inactive station root.
    private TMP_InputField input = null!;
    private Gate? gate;
    private string expected = StockCatalog.DefaultPinCode;
    private bool queued;

    internal void Bind(PinCodeTemp control, TMP_InputField field, string code, Gate? target)
    {
        keypad = control;
        input = field;
        gate = target;
        expected = code;
        input.characterLimit = code.Length;
        input.contentType = TMP_InputField.ContentType.Pin;
        input.SetTextWithoutNotify(string.Empty);
        input.onValueChanged.AddListener(text =>
        {
            // The in-game keyboard submits with its own Done button.
            queued = text.Length == expected.Length && InputHandler.CurrentDevice != InputDeviceKind.Gamepad;
        });
        input.onSubmit.AddListener(_ => queued = true);
        keypad.OnConfirmed.AddListener(Confirm);
        keypad.OnLeft.AddListener(() =>
        {
            queued = false;
            input.SetTextWithoutNotify(string.Empty);
        });
        if (gate != null) gate.Lock();
    }

    private void LateUpdate()
    {
        if (!queued) return;
        queued = false;
        if (keypad.CurrentInteractor != null && input.text.Length > 0) keypad.Confirm();
    }

    private void Confirm()
    {
        queued = false;
        if (keypad.CurrentInteractor == null || input.text.Length == 0) return;
        if (string.Equals(input.text, expected, StringComparison.Ordinal))
        {
            keypad.Validate();
            if (gate != null)
            {
                gate.Unlock();
                gate.Open();
            }
            else MessagePopUp.Instance.Show("PIN accepted.");
        }
        else
        {
            input.SetTextWithoutNotify(string.Empty);
            input.Select();
            input.ActivateInputField();
            keypad.Deny();
            MessagePopUp.Instance.Show("Incorrect PIN.");
        }
    }
}
