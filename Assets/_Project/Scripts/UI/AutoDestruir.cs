using UnityEngine;

/// <summary>Destrói o objeto depois de alguns segundos (usado nos avisos). Adicionado por código.</summary>
public class AutoDestruir : MonoBehaviour
{
    public float segundos = 3f;

    private void Update()
    {
        segundos -= Time.unscaledDeltaTime;
        if (segundos <= 0f) Destroy(gameObject);
    }
}
