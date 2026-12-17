using UnityEngine;

/// <summary>Conta diálogos abertos (ver UIFabrica.ModaisAbertos). Adicionado por código.</summary>
public class MarcadorModal : MonoBehaviour
{
    private void OnEnable() => UIFabrica.ModaisAbertos++;
    private void OnDisable() => UIFabrica.ModaisAbertos = Mathf.Max(0, UIFabrica.ModaisAbertos - 1);
}
