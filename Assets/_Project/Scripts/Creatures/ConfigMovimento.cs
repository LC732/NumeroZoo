using UnityEngine;

/// <summary>
/// Como a criatura se mexe quando está visível.
/// Parado  = só a animação do modelo (se houver).
/// Flutuar = sobe/desce e balança a cabeça (o comportamento antigo do Parrot).
/// Vagar   = passeia devagar em volta do ponto onde foi colocada (bom para peixes e abelhas).
/// </summary>
public enum TipoMovimento
{
    Parado = 0,
    Flutuar = 1,
    Vagar = 2
}

[System.Serializable]
public class ConfigMovimento
{
    public TipoMovimento tipo = TipoMovimento.Flutuar;

    [Header("Flutuar - balanço (graus)")]
    [Tooltip("Velocidade da oscilação de rotação (mín, máx). Cada criatura sorteia um valor.")]
    public Vector2 velocidadeGiro = new Vector2(1.3f, 2.4f);
    [Tooltip("Amplitude da oscilação de rotação em graus (mín, máx).")]
    public Vector2 amplitudeGiro = new Vector2(18f, 38f);
    [Tooltip("Multiplicador aplicado à amplitude no eixo Y (o Parrot usava 0.7).")]
    public float fatorGiroY = 0.7f;

    [Header("Flutuar - sobe e desce (unidades)")]
    public Vector2 velocidadeSobeDesce = new Vector2(1.8f, 3.2f);
    [Tooltip("Deslocamento vertical máximo (mín, máx).")]
    public Vector2 amplitudeSobeDesce = new Vector2(0.05f, 0.12f);

    [Header("Vagar")]
    [Tooltip("Raio da área em volta do ponto inicial por onde a criatura passeia.")]
    public float raioVagar = 1.5f;
    [Tooltip("0 = só no plano; 1 = esfera completa.")]
    [Range(0f, 1f)] public float fatorVerticalVagar = 0.3f;
    public float velocidadeVagar = 0.8f;
    public float velocidadeVirar = 4f;
    [Tooltip("Correção (graus) para modelos cuja frente não aponta para +Z.")]
    public float ajusteFrente = 0f;

    [Header("Animação do modelo")]
    [Tooltip("Velocidade da animação (mín, máx). O Parrot usava 0.2.")]
    public Vector2 velocidadeAnimacao = new Vector2(1f, 1f);
    [Tooltip("Começa cada criatura em um ponto aleatório da animação, para não ficarem sincronizadas.")]
    public bool inicioAleatorioAnimacao = true;

    public ConfigMovimento Clonar() => (ConfigMovimento)MemberwiseClone();
}
