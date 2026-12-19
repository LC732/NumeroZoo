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

    public AcessorioModelo Acessorio { get; private set; }

    public bool EhAnimal => Dados.papel == PapelObjeto.Animal;

    // Tamanho atual no mundo (pela caixa do modelo normalizado × escala)
    public float AlturaMundo => Modelo.Limites.size.y * Dados.escala;
    public float LarguraMundo => Modelo.Limites.size.x * Dados.escala;
    public float ProfundidadeMundo => Modelo.Limites.size.z * Dados.escala;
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
    //
    // A rotação é guardada como ângulos (x = inclinar frente/trás, y = virar, z = inclinar de lado)
    // e nunca é relida do Quaternion: assim as barras do editor não "pulam" (ex.: 100° virar -80°).

    /// <summary>Rotação atual em graus, de -180 a 180 em cada eixo.</summary>
    public Vector3 Rotacao => Dados.rotacao;

    public void AplicarTransformDosDados()
    {
        DefinirPose(Dados.posicao, Dados.rotacao, Dados.escala);
    }

    public void Mover(Vector3 posicaoLocal) => DefinirPose(posicaoLocal, Dados.rotacao, Dados.escala);
    public void Redimensionar(float escala) => DefinirPose(Dados.posicao, Dados.rotacao, escala);
    public void Rotacionar(Vector3 graus) => DefinirPose(Dados.posicao, graus, Dados.escala);

    /// <summary>Aplica posição/rotação/tamanho e atualiza o ponto de referência do movimento da criatura.</summary>
    public void DefinirPose(Vector3 posicao, Vector3 rotacao, float escala)
    {
        escala = Mathf.Clamp(escala, EscalaMinima, EscalaMaxima);
        rotacao = new Vector3(Mathf.DeltaAngle(0f, rotacao.x), Mathf.DeltaAngle(0f, rotacao.y), Mathf.DeltaAngle(0f, rotacao.z));
        var q = Quaternion.Euler(rotacao);

        transform.localPosition = posicao;
        transform.localRotation = q;
        transform.localScale = Vector3.one * escala;

        Dados.posicao = posicao;
        Dados.rotacao = rotacao;
        Dados.escala = escala;

        if (Criatura != null) Criatura.DefinirPoseBase(posicao, q);
        if (Acessorio != null) Acessorio.Atualizar();
    }

    /// <summary>Liga o suporte/buraco que acompanha este modelo.</summary>
    public void ConfigurarAcessorio(AmbienteProcedural ambiente)
    {
        if (Acessorio == null) Acessorio = gameObject.AddComponent<AcessorioModelo>();
        Acessorio.Configurar(this, ambiente);
    }

    public void DefinirSuporte(TipoSuporte suporte)
    {
        Dados.suporte = suporte;
        if (Acessorio != null) Acessorio.Atualizar();
    }

    public void CopiarTransformParaDados()
    {
        // Os dados já são atualizados a cada mudança; a rotação nunca é relida do Quaternion.
        Dados.posicao = transform.localPosition;
        Dados.escala = transform.localScale.x;
    }

    /// <summary>O colisor só serve para clicar no editor; no jogo fica desligado.</summary>
    public void DefinirSelecionavel(bool selecionavel)
    {
        if (Colisor != null) Colisor.enabled = selecionavel;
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
