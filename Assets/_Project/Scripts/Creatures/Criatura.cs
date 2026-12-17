using UnityEngine;

/// <summary>
/// Versão genérica do antigo Parrot. Serve para qualquer animal (peixe, abelha, arara ou
/// um modelo GLB importado pelo usuário). Quem decide se ela aparece é o GerenciadorCriaturas.
///
/// - Dispara a partícula ao aparecer e ao sumir (igual ao Parrot).
/// - Começa a animação em um ponto aleatório (funciona com Animator e com Animation legado do GLB).
/// - Move-se sozinha conforme o TipoMovimento, sempre relativa à "pose base"
///   (posição/rotação onde foi colocada), então nunca "escorrega" para longe.
/// </summary>
[DisallowMultipleComponent]
public class Criatura : MonoBehaviour
{
    [Header("Partícula ao aparecer/sumir")]
    [SerializeField] private ParticleSystem particlePrefab;

    [Header("Movimento")]
    [Tooltip("Se marcado, usa a configuração padrão do GerenciadorCriaturas e ignora a de baixo.")]
    [SerializeField] private bool usarConfigDoGerenciador = true;
    [SerializeField] private ConfigMovimento config = new ConfigMovimento();

    /// <summary>Quando pausada (modo edição), fica parada na pose base, mas a animação continua.</summary>
    public bool Pausada
    {
        get => pausada;
        set
        {
            if (pausada == value) return;
            pausada = value;
            if (pausada) VoltarParaPoseBase();
        }
    }

    public ConfigMovimento Config => config;
    public ParticleSystem PrefabParticula => particlePrefab;
    public bool UsaConfigDoGerenciador => usarConfigDoGerenciador;

    private bool pausada;
    private bool inicializada;
    private bool poseCapturada;
    private bool aleatorizarAnimacaoPendente;

    private Vector3 posicaoBase;
    private Quaternion rotacaoBase;

    private ParticleSystem particula;
    private Animator animator;
    private Animation animacaoLegada;

    // Parâmetros sorteados por criatura (para não ficarem sincronizadas)
    private float fase, velGiro, ampGiro, velSobe, ampSobe;
    private Vector3 alvoVagar;

    // ------------------------------------------------------------------ ciclo de vida

    private void Awake()
    {
        Inicializar();
    }

    private void Inicializar()
    {
        if (inicializada) return;
        inicializada = true;

        if (!poseCapturada) CapturarPoseBase();
        BuscarAnimadores();
        SortearParametros();
    }

    private void OnEnable()
    {
        Inicializar();
        SortearParametros();
        aleatorizarAnimacaoPendente = true;
        TocarParticula(true);
    }

    private void OnDisable()
    {
        VoltarParaPoseBase();
        TocarParticula(false);
    }

    private void OnDestroy()
    {
        if (particula != null) Destroy(particula.gameObject);
    }

    private void Update()
    {
        // Feito aqui (e não no OnEnable) porque o Animation/Animator pode ser habilitado
        // depois desta componente no mesmo frame.
        if (aleatorizarAnimacaoPendente)
        {
            aleatorizarAnimacaoPendente = false;
            AleatorizarAnimacao();
        }

        if (pausada) return;

        switch (config.tipo)
        {
            case TipoMovimento.Flutuar: AtualizarFlutuar(); break;
            case TipoMovimento.Vagar: AtualizarVagar(); break;
        }
    }

    // ------------------------------------------------------------------ API pública

    /// <summary>Usa uma configuração própria (ignora a do gerenciador).</summary>
    public void Configurar(ConfigMovimento novaConfig)
    {
        usarConfigDoGerenciador = false;
        config = novaConfig != null ? novaConfig.Clonar() : new ConfigMovimento();
        SortearParametros();
        VoltarParaPoseBase();
    }

    /// <summary>Chamado pelo GerenciadorCriaturas: aplica os padrões que estiverem faltando.</summary>
    public void AplicarPadroes(ConfigMovimento padrao, ParticleSystem particulaPadrao)
    {
        if (usarConfigDoGerenciador && padrao != null)
        {
            config = padrao.Clonar();
            SortearParametros();
        }

        if (particlePrefab == null && particulaPadrao != null)
            particlePrefab = particulaPadrao;
    }

    public void DefinirParticula(ParticleSystem prefab)
    {
        if (particlePrefab == prefab) return;
        particlePrefab = prefab;
        if (particula != null) Destroy(particula.gameObject);
        particula = null;
    }

    /// <summary>Guarda a posição/rotação atuais como ponto de referência do movimento.</summary>
    public void CapturarPoseBase()
    {
        posicaoBase = transform.localPosition;
        rotacaoBase = transform.localRotation;
        poseCapturada = true;
        SortearAlvoVagar();
    }

    public void DefinirPoseBase(Vector3 posicaoLocal, Quaternion rotacaoLocal)
    {
        posicaoBase = posicaoLocal;
        rotacaoBase = rotacaoLocal;
        poseCapturada = true;
        VoltarParaPoseBase();
        SortearAlvoVagar();
    }

    public void VoltarParaPoseBase()
    {
        if (!poseCapturada) return;
        transform.localPosition = posicaoBase;
        transform.localRotation = rotacaoBase;
    }

    /// <summary>Procura de novo Animator/Animation (útil depois de trocar o modelo).</summary>
    public void BuscarAnimadores()
    {
        animator = GetComponentInChildren<Animator>(true);
        animacaoLegada = GetComponentInChildren<Animation>(true);
    }

    // ------------------------------------------------------------------ movimento

    private void SortearParametros()
    {
        fase = Random.Range(0f, 100f);
        velGiro = Random.Range(config.velocidadeGiro.x, config.velocidadeGiro.y);
        ampGiro = Random.Range(config.amplitudeGiro.x, config.amplitudeGiro.y);
        velSobe = Random.Range(config.velocidadeSobeDesce.x, config.velocidadeSobeDesce.y);
        ampSobe = Random.Range(config.amplitudeSobeDesce.x, config.amplitudeSobeDesce.y);
    }

    private void AtualizarFlutuar()
    {
        float t = Time.time;

        float onda = Mathf.Sin(t * velGiro + fase);
        transform.localRotation = rotacaoBase * Quaternion.Euler(0f, -onda * ampGiro * config.fatorGiroY, 0f);

        float sobe = Mathf.Sin(t * velSobe + fase) * ampSobe;
        transform.localPosition = posicaoBase + Vector3.up * sobe;
    }

    private void AtualizarVagar()
    {
        Vector3 pos = transform.localPosition;
        Vector3 delta = alvoVagar - pos;

        if (delta.sqrMagnitude < 0.01f)
        {
            SortearAlvoVagar();
            return;
        }

        Vector3 dir = delta.normalized;
        transform.localPosition = pos + dir * (config.velocidadeVagar * Time.deltaTime);

        Vector3 dirPlana = new Vector3(dir.x, 0f, dir.z);
        if (dirPlana.sqrMagnitude > 0.0001f)
        {
            Quaternion alvo = Quaternion.LookRotation(dirPlana) * Quaternion.Euler(0f, config.ajusteFrente, 0f);
            float k = 1f - Mathf.Exp(-config.velocidadeVirar * Time.deltaTime);
            transform.localRotation = Quaternion.Slerp(transform.localRotation, alvo, k);
        }
    }

    private void SortearAlvoVagar()
    {
        Vector3 r = Random.insideUnitSphere * config.raioVagar;
        r.y *= config.fatorVerticalVagar;
        alvoVagar = posicaoBase + r;
    }

    // ------------------------------------------------------------------ animação e partícula

    private void AleatorizarAnimacao()
    {
        float velocidade = Random.Range(config.velocidadeAnimacao.x, config.velocidadeAnimacao.y);

        if (animator != null && animator.isActiveAndEnabled && animator.runtimeAnimatorController != null)
        {
            if (config.inicioAleatorioAnimacao)
                animator.Play(0, 0, Random.value); // 0 = estado atual
            animator.speed = velocidade;
        }

        if (animacaoLegada != null && animacaoLegada.isActiveAndEnabled)
        {
            if (!animacaoLegada.isPlaying && animacaoLegada.clip != null)
                animacaoLegada.Play(animacaoLegada.clip.name);

            foreach (AnimationState estado in animacaoLegada)
            {
                estado.speed = velocidade;
                if (config.inicioAleatorioAnimacao && animacaoLegada.IsPlaying(estado.name))
                    estado.normalizedTime = Random.value;
            }
        }
    }

    private void TocarParticula(bool podeCriar)
    {
        if (particula == null)
        {
            // Não cria objetos durante o descarregamento da cena.
            if (!podeCriar || particlePrefab == null || !gameObject.scene.isLoaded) return;
            particula = Instantiate(particlePrefab, transform.position, Quaternion.identity);
        }

        particula.transform.position = transform.position;
        particula.Play();
    }
}
