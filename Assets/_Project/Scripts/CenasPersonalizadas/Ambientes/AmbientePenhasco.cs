using UnityEngine;

/// <summary>
/// Paredão de pedra low poly em camadas de cinza com veios bege, brancos e pretos, ocupando a tela inteira.
/// Os bichos ficam em tocas na pedra (suporte "Buraco"), que acompanham cada um.
///
/// AJUSTES FINOS: os campos abaixo podem ser mudados no Inspector durante o Play
/// (objeto [CenaPersonalizada] > Ambiente_Penhasco) e aplicados com o botão direito
/// no componente > "Reconstruir". Depois é só copiar os valores bons para cá.
/// </summary>
public class AmbientePenhasco : AmbienteProcedural
{
    [Header("Paredão")]
    [Tooltip("Distância da câmera até o paredão.")]
    public float distancia = 12f;
    [Tooltip("Até que altura da tela vai o paredão (0..1). Acima de 1 a pedra ocupa a tela toda.")]
    [Range(0.5f, 1.6f)] public float topoDaParede = 1.25f;
    [Tooltip("Relevo da pedra, em fração da largura do paredão.")]
    public float relevo = 0.03f;
    [Tooltip("Colunas da malha GROSSA (tamanho das facetas do relevo).")]
    public int colunas = 34;
    [Tooltip("Quantas vezes a malha grossa é dividida para os buracos ficarem bem formados.")]
    [Range(1, 8)] public int subdivisao = 4;
    public int semente = 7;

    [Header("Cores (camadas de baixo para cima): cinzas com veios bege-acinzentado, branco e preto")]
    public string[] coresCamadas =
    {
        "#7E8489", "#8E9499", "#A2A7AB", "#CBC6BD", "#868C91", "#6F757B", "#B7BCC0",
        "#EDEBE6", "#7A8085", "#94999E", "#3A3D41", "#A9AEB2", "#BDB8AF", "#80868B",
    };
    public string corCeu = "#BFD3E0";
    public string corInteriorBuraco = "#2B2E31";
    public string corBordaBuraco = "#5C6166";
    [Header("Toca")]
    public string corMoldura = "#A4A7A9";      // cinza um pouco mais claro que a pedra em volta
    public string corParedeToca = "#55595E";
    public string corFundoToca = "#232528";

    public override string[] CoresToca => new[] { corMoldura, corParedeToca, corFundoToca };
    public override float IrregularidadeMoldura => 0.14f;
    public override float CoberturaRelevo => relevo * 2.5f * Mathf.Max(1f, larguraVista);
    private float larguraVista = 1f;

    private static readonly Vector2[] lugares =
    {
        new Vector2(0.18f, 0.84f), new Vector2(0.39f, 0.87f), new Vector2(0.61f, 0.87f), new Vector2(0.82f, 0.84f),
        new Vector2(0.10f, 0.60f), new Vector2(0.90f, 0.60f),
        new Vector2(0.10f, 0.36f), new Vector2(0.90f, 0.36f),
        new Vector2(0.17f, 0.12f), new Vector2(0.83f, 0.12f),
    };

    public override Vector2[] Lugares => lugares;
    public override TipoSuporte SuportePadrao => TipoSuporte.Buraco;
    public override TipoSuporte[] SuportesDisponiveis => new[] { TipoSuporte.Buraco, TipoSuporte.Nenhum };

    protected override void Construir()
    {
        Distancia = distancia;
        // céu quase não aparece, mas define a luz ambiente: neutra, para o cinza não puxar para cor nenhuma
        ConfigurarCeu(Paleta.Hex(corCeu), Paleta.Hex("#E4ECF2"), Paleta.Hex("#E9E4DA"), Paleta.Hex("#5E6266"));
        CriarSol(Paleta.Hex("#FFF6E8"), 1.15f, 42f, 35f);

        MolduraVisivel(distancia, out var origem, out var rot, out var min, out var max);
        float alturaTela = max.y - min.y;
        float larguraTela = max.x - min.x;
        float largura = larguraTela * 1.3f;
        float baseY = min.y - alturaTela * 0.25f;
        float topoY = min.y + alturaTela * topoDaParede;
        float cx = (min.x + max.x) * 0.5f;
        float relevoAbs = largura * relevo;
        larguraVista = largura; // para a moldura cobrir o relevo

        // --- paredão (malha deformável: os buracos são abertos nela)
        var parede = new GameObject("Paredao");
        parede.transform.SetParent(transform, false);
        parede.transform.SetPositionAndRotation(origem + rot * new Vector3(cx, baseY, 0f), rot);
        var mats = new Material[coresCamadas.Length + 2];
        for (int i = 0; i < coresCamadas.Length; i++) mats[i] = Paleta.Mat(coresCamadas[i]);
        mats[coresCamadas.Length] = Paleta.Mat(corInteriorBuraco);
        mats[coresCamadas.Length + 1] = Paleta.Mat(corBordaBuraco);
        deformavel = SuperficieDeformavel.CriarParede(parede, largura, topoY - baseY, colunas, subdivisao,
                                                      relevoAbs, coresCamadas.Length, semente, mats);
        superficie = parede.GetComponent<MeshCollider>();
    }
}
