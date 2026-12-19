using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Substituto genérico do ParrotManager (e de qualquer outro "XxxManager" de animais).
///
/// Uso nas cenas fixas:
///   1. Trocar o ParrotManager por este componente e apontar o "container"
///      (o nó vazio cujos FILHOS DIRETOS são os animais, na ordem de aparição).
///   2. Remover o componente Parrot dos animais. Se o filho não tiver Criatura,
///      ela é adicionada automaticamente em tempo de execução.
///   3. Quem chamava parrotManager.SetQuantidade(n) passa a chamar
///      gerenciador.SetQuantidade(n) (mesma assinatura).
///
/// Nas cenas criadas pelo usuário, o MontadorCenaPersonalizada usa DefinirCriaturas()
/// para trocar os animais originais pelos modelos importados.
/// </summary>
public class GerenciadorCriaturas : MonoBehaviour
{
    /// <summary>Último gerenciador carregado (há um por cena).</summary>
    public static GerenciadorCriaturas Instancia { get; private set; }

    [Header("Criaturas")]
    [Tooltip("Nó vazio cujos filhos diretos são as criaturas, na ordem em que aparecem.")]
    public Transform container;

    [Tooltip("Preenchida automaticamente a partir do container se ficar vazia.")]
    [SerializeField] private List<Criatura> criaturas = new List<Criatura>();

    [Header("Interface")]
    [SerializeField] private TextMeshProUGUI textoQuantidade;

    [Header("Início")]
    [Tooltip("Escuta o ContagemAnimais (gesto da câmera + teclado 0–9). É o normal no jogo.")]
    [SerializeField] private bool ouvirContagemAnimais = true;
    [SerializeField] private bool aplicarQuantidadeInicial = true;
    [SerializeField, Range(0, 10)] private int quantidadeInicial = 0;

    [Header("Padrões aplicados às criaturas que não têm configuração própria")]
    [SerializeField] private ConfigMovimento configPadrao = new ConfigMovimento();
    [SerializeField] private ParticleSystem particulaPadrao;

    [Header("Eventos")]
    public UnityEvent<int> aoMudarQuantidade = new UnityEvent<int>();

    /// <summary>Quantidade mostrada (limitada ao número de criaturas).</summary>
    public int Quantidade { get; private set; }
    /// <summary>Último valor pedido (câmera/teclado), antes do limite.</summary>
    public int QuantidadePedida { get; private set; }
    public int Capacidade => criaturas.Count;
    public IReadOnlyList<Criatura> Criaturas => criaturas;
    public ConfigMovimento ConfigPadrao => configPadrao;

    /// <summary>
    /// No modo edição todas as criaturas ficam visíveis e paradas, independentemente
    /// da quantidade pedida pela câmera ou pelo teclado.
    /// </summary>
    public bool ModoEdicao
    {
        get => modoEdicao;
        set
        {
            modoEdicao = value;
            AplicarVisibilidade();
        }
    }

    private bool modoEdicao;
    private bool avisouTexto;
    private bool precisaAplicar = true;

    private static readonly string[] Numeros = { "0", "1", "2", "3", "4", "5", "6", "7", "8", "9", "10" };
    private static string TextoNumero(int n) => n >= 0 && n < Numeros.Length ? Numeros[n] : n.ToString();

    // ------------------------------------------------------------------ ciclo de vida

    private void Awake()
    {
        Instancia = this;

        if (criaturas.Count == 0 && container != null)
            DescobrirCriaturas();

        foreach (var c in criaturas)
            if (c != null) c.AplicarPadroes(configPadrao, particulaPadrao);
    }

    private void OnEnable()
    {
        // Mesmo método assinado duas vezes não duplica: o -= antes garante uma assinatura só.
        ContagemAnimais.AoMudar -= SetQuantidade;
        if (ouvirContagemAnimais) ContagemAnimais.AoMudar += SetQuantidade;
    }

    private void OnDisable()
    {
        ContagemAnimais.AoMudar -= SetQuantidade;
    }

    private void Start()
    {
        if (ouvirContagemAnimais)
            SetQuantidade(ContagemAnimais.Valor); // continua com a quantidade que já estava (ex.: vindo do menu)
        else if (aplicarQuantidadeInicial)
            SetQuantidade(quantidadeInicial);
    }

    private void OnDestroy()
    {
        if (Instancia == this) Instancia = null;
    }

    // ------------------------------------------------------------------ API pública

    /// <summary>Mesma assinatura do ParrotManager.SetQuantidade.</summary>
    public void SetQuantidade(int quantidade)
    {
        int pedida = Mathf.Max(0, quantidade);
        int mostrada = Mathf.Clamp(quantidade, 0, criaturas.Count);

        // Quem lê a câmera costuma chamar isto TODO frame com o mesmo valor:
        // sem esta checagem, cada chamada criaria uma string nova (lixo para o GC).
        if (!precisaAplicar && pedida == QuantidadePedida && mostrada == Quantidade) return;
        precisaAplicar = false;

        QuantidadePedida = pedida;
        Quantidade = mostrada;
        AplicarVisibilidade();

        if (textoQuantidade != null)
            textoQuantidade.text = TextoNumero(Quantidade);
        else if (!avisouTexto)
        {
            avisouTexto = true;
            Debug.LogWarning($"[{name}] textoQuantidade não atribuído no Inspector.");
        }

        aoMudarQuantidade?.Invoke(Quantidade);
    }

    /// <summary>
    /// Troca a lista de criaturas. As que saírem da lista são escondidas.
    /// A quantidade atual é reaplicada sobre a nova lista.
    /// </summary>
    public void DefinirCriaturas(IEnumerable<Criatura> novas)
    {
        var novaLista = new List<Criatura>();
        if (novas != null)
            foreach (var c in novas)
                if (c != null) novaLista.Add(c);

        foreach (var antiga in criaturas)
            if (antiga != null && !novaLista.Contains(antiga))
                antiga.gameObject.SetActive(false);

        criaturas = novaLista;
        precisaAplicar = true;
        SetQuantidade(QuantidadePedida); // reaplica o último pedido sobre a nova lista
    }

    /// <summary>
    /// Partícula usada pelas criaturas desta cena (a padrão ou a da primeira criatura que tiver).
    /// O montador reaproveita isso para os modelos importados.
    /// </summary>
    public ParticleSystem ObterParticula()
    {
        if (particulaPadrao != null) return particulaPadrao;
        foreach (var c in criaturas)
            if (c != null && c.PrefabParticula != null) return c.PrefabParticula;
        return null;
    }

    /// <summary>Lê de novo os filhos do container.</summary>
    [ContextMenu("Descobrir criaturas no container")]
    public void DescobrirCriaturas()
    {
        criaturas.Clear();
        if (container == null) return;

        for (int i = 0; i < container.childCount; i++)
        {
            var filho = container.GetChild(i);
            var c = filho.GetComponent<Criatura>();
            if (c == null) c = filho.gameObject.AddComponent<Criatura>();
            criaturas.Add(c);
        }
    }

    // ------------------------------------------------------------------ interno

    private void AplicarVisibilidade()
    {
        for (int i = 0; i < criaturas.Count; i++)
        {
            var c = criaturas[i];
            if (c == null) continue;

            bool ativa = modoEdicao || i < Quantidade;
            if (c.gameObject.activeSelf != ativa)
                c.gameObject.SetActive(ativa);

            c.Pausada = modoEdicao;
        }
    }
}
