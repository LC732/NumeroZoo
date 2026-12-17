using UnityEngine;

/// <summary>
/// Fica na raiz de cada modelo GLB colocado numa cena personalizada.
/// Liga os dados salvos (DadosObjeto) ao objeto na cena.
///
/// Hierarquia: [ModeloInstanciado + BoxCollider (+ Criatura se for animal)]
///               └ Modelo (clone do molde normalizado)
/// </summary>
[DisallowMultipleComponent]
public class ModeloInstanciado : MonoBehaviour
{
    public const float EscalaMinima = 0.05f;
    public const float EscalaMaxima = 50f;

    public DadosObjeto Dados { get; private set; }
    public ModeloGlb Modelo { get; private set; }
    public Criatura Criatura { get; private set; }
    public BoxCollider Colisor { get; private set; }
    public Animation Animacao { get; private set; }

    public bool EhAnimal => Dados.papel == PapelObjeto.Animal;
    public bool TemAnimacao => Modelo.TemAnimacao && Animacao != null;

    public static ModeloInstanciado Criar(ModeloGlb modelo, DadosObjeto dados, Transform pai,
                                          ConfigMovimento configBase, ParticleSystem particula)
    {
        var raiz = new GameObject(string.IsNullOrEmpty(dados.nomeModelo) ? "Objeto" : dados.nomeModelo);
        raiz.SetActive(false);
        raiz.transform.SetParent(pai, false);

        var mi = raiz.AddComponent<ModeloInstanciado>();
        mi.Dados = dados;
        mi.Modelo = modelo;

        ImportadorGlb.Instanciar(modelo, raiz.transform);
        mi.Animacao = raiz.GetComponentInChildren<Animation>(true);

        mi.Colisor = raiz.AddComponent<BoxCollider>();
        mi.Colisor.center = modelo.Limites.center;
        mi.Colisor.size = Vector3.Max(modelo.Limites.size, Vector3.one * 0.05f);

        mi.AplicarTransformDosDados();
        mi.AplicarAnimacao();
        mi.AplicarPapel(configBase, particula);

        // Decoração aparece já; animal fica inativo até o GerenciadorCriaturas decidir.
        if (!mi.EhAnimal) raiz.SetActive(true);
        return mi;
    }

    // ------------------------------------------------------------------ transformação

    public void AplicarTransformDosDados()
    {
        DefinirPose(Dados.posicao, Quaternion.Euler(Dados.rotacao), Dados.escala);
    }

    /// <summary>Move o objeto e atualiza o ponto de referência do movimento da criatura.</summary>
    public void DefinirPose(Vector3 posicao, Quaternion rotacao, float escala)
    {
        escala = Mathf.Clamp(escala, EscalaMinima, EscalaMaxima);
        transform.localPosition = posicao;
        transform.localRotation = rotacao;
        transform.localScale = Vector3.one * escala;

        Dados.posicao = posicao;
        Dados.rotacao = rotacao.eulerAngles;
        Dados.escala = escala;

        if (Criatura != null) Criatura.DefinirPoseBase(posicao, rotacao);
    }

    public void CopiarTransformParaDados()
    {
        // Animais pausados (modo edição) estão na pose base, que é o que deve ser salvo.
        Dados.posicao = transform.localPosition;
        Dados.rotacao = transform.localRotation.eulerAngles;
        Dados.escala = transform.localScale.x;
    }

    // ------------------------------------------------------------------ animação

    public void AplicarAnimacao()
    {
        if (Animacao == null || Modelo.Animacoes.Length == 0) return;

        string nome = Dados.animacao;
        if (string.IsNullOrEmpty(nome) || Animacao.GetClip(nome) == null)
            nome = Modelo.Animacoes[0];

        var clip = Animacao.GetClip(nome);
        if (clip == null) return;

        Dados.animacao = nome;
        Animacao.clip = clip;
        Animacao.playAutomatically = true;
        Animacao.wrapMode = WrapMode.Loop;
        foreach (AnimationState estado in Animacao) estado.wrapMode = WrapMode.Loop;

        if (Animacao.isActiveAndEnabled) Animacao.Play(nome);
    }

    /// <summary>Passa para o próximo clipe de animação do modelo.</summary>
    public string ProximaAnimacao()
    {
        if (Modelo.Animacoes.Length == 0) return null;
        int i = System.Array.IndexOf(Modelo.Animacoes, Dados.animacao);
        Dados.animacao = Modelo.Animacoes[(i + 1) % Modelo.Animacoes.Length];
        AplicarAnimacao();
        return Dados.animacao;
    }

    // ------------------------------------------------------------------ papel e movimento

    public void AplicarPapel(ConfigMovimento configBase, ParticleSystem particula)
    {
        if (EhAnimal)
        {
            if (Criatura == null) Criatura = gameObject.AddComponent<Criatura>();
            Criatura.DefinirParticula(particula);
            Criatura.DefinirPoseBase(transform.localPosition, transform.localRotation);
            AplicarMovimento(configBase);
        }
        else if (Criatura != null)
        {
            Criatura.Pausada = true; // volta para a pose base antes de sair
            Destroy(Criatura);
            Criatura = null;
            gameObject.SetActive(true);
        }
    }

    public void AplicarMovimento(ConfigMovimento configBase)
    {
        if (Criatura == null) return;
        var cfg = configBase != null ? configBase.Clonar() : new ConfigMovimento();
        cfg.tipo = Dados.movimento;
        cfg.ajusteFrente = Dados.ajusteFrente;
        bool pausada = Criatura.Pausada;
        Criatura.Configurar(cfg);
        Criatura.Pausada = pausada;
    }
}
