using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Leitura de mouse/teclado para o editor de cena.
/// Usa o Input System novo quando ativo e cai para o Input Manager antigo caso contrário.
/// </summary>
public static class EntradaEditor
{
    public enum Tecla { Delete, D, S, Q, E, A }

#if ENABLE_INPUT_SYSTEM
    public static Vector2 PosicaoMouse => Mouse.current != null ? Mouse.current.position.ReadValue() : Vector2.zero;
    public static bool EsquerdoApertou => Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
    public static bool EsquerdoSegurando => Mouse.current != null && Mouse.current.leftButton.isPressed;
    public static bool DireitoSegurando => Mouse.current != null && Mouse.current.rightButton.isPressed;
    /// <summary>-1, 0 ou 1 (só o sentido: o valor bruto muda muito entre sistemas).</summary>
    public static float Rolagem
    {
        get
        {
            if (Mouse.current == null) return 0f;
            float y = Mouse.current.scroll.ReadValue().y;
            return y == 0f ? 0f : Mathf.Sign(y);
        }
    }
    public static bool Shift => Keyboard.current != null && Keyboard.current.shiftKey.isPressed;
    public static bool Ctrl => Keyboard.current != null && (Keyboard.current.ctrlKey.isPressed ||
                                                            Keyboard.current.leftCommandKey.isPressed ||
                                                            Keyboard.current.rightCommandKey.isPressed);

    public static bool Apertou(Tecla t)
    {
        var k = Keyboard.current;
        if (k == null) return false;
        switch (t)
        {
            case Tecla.Delete: return k.deleteKey.wasPressedThisFrame;
            case Tecla.D: return k.dKey.wasPressedThisFrame;
            case Tecla.S: return k.sKey.wasPressedThisFrame;
            case Tecla.Q: return k.qKey.wasPressedThisFrame;
            case Tecla.E: return k.eKey.wasPressedThisFrame;
            case Tecla.A: return k.aKey.wasPressedThisFrame;
        }
        return false;
    }
#else
    public static Vector2 PosicaoMouse => Input.mousePosition;
    public static bool EsquerdoApertou => Input.GetMouseButtonDown(0);
    public static bool EsquerdoSegurando => Input.GetMouseButton(0);
    public static bool DireitoSegurando => Input.GetMouseButton(1);
    public static float Rolagem => Input.mouseScrollDelta.y == 0 ? 0f : Mathf.Sign(Input.mouseScrollDelta.y);
    public static bool Shift => Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
    public static bool Ctrl => Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl) ||
                               Input.GetKey(KeyCode.LeftCommand) || Input.GetKey(KeyCode.RightCommand);

    public static bool Apertou(Tecla t)
    {
        switch (t)
        {
            case Tecla.Delete: return Input.GetKeyDown(KeyCode.Delete);
            case Tecla.D: return Input.GetKeyDown(KeyCode.D);
            case Tecla.S: return Input.GetKeyDown(KeyCode.S);
            case Tecla.Q: return Input.GetKeyDown(KeyCode.Q);
            case Tecla.E: return Input.GetKeyDown(KeyCode.E);
            case Tecla.A: return Input.GetKeyDown(KeyCode.A);
        }
        return false;
    }
#endif
}
