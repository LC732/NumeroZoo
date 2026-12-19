using UnityEngine;

/// <summary>
/// Tronco gigante low poly, com casca em duas cores (como nos desenhos), que ocupa a tela inteira:
/// o raio é calculado a partir da câmera para não sobrar céu nem chão nas bordas.
/// Só o pedaço visível do tronco é gerado (arco), para a malha continuar leve.
/// Os bichos ficam em buracos no tronco ou em galhos (suportes "Buraco" e "Galho").
///
/// AJUSTES FINOS: igual ao Penhasco — mudar no Inspector durante o Play
/// ([CenaPersonalizada] > Ambiente_Tronco) e botão direito > "Reconstruir".
/// </summary>
public class AmbienteTronco : AmbienteProcedural
{
    [Header("Tronco")]
    public float distancia = 12f;
    [Tooltip("Largura MÍNIMA do tronco em fração da largura da tela. Se não bastar para cobrir a tela, o raio cresce sozinho.")]
    [Range(0.4f, 3f)] public float larguraTronco = 1.6f;
    [Tooltip("Folga além das bordas da tela (fração), para nunca aparecer o fundo.")]
    [Range(0f, 0.5f)] public float folgaBordas = 0.08f;
    [Tooltip("Quantas faixas de casca (facetas grossas) aparecem de um lado a outro da tela.")]
    [Range(6, 30)] public int faixasNaTela = 12;
    [Tooltip("Profundidade dos sulcos da casca, em fração da largura da tela.")]
    [Range(0f, 0.05f)] public float relevoCasca = 0.008f;
    [Tooltip("Tremor (irregularidade) da casca, em fração da largura da tela.")]
    [Range(0f, 0.05f)] public float tremorCasca = 0.004f;
    [Tooltip("Anéis da malha GROSSA por altura de tela.")]
    public int aneis = 6;
    [Tooltip("Subdivisão da malha fina, onde os buracos são abertos.")]
    [Range(1, 10)] public int subdivisaoLados = 6;
    [Range(1, 12)] public int subdivisaoAneis = 8;
    public int semente = 3;

    [Header("Cores")]
    public string[] coresCasca = { "#A0602F", "#B06D38" };
    public string corCeu = "#8FD3FF";
    public string corInteriorBuraco = "#3A2314";
    public string corBordaBuraco = "#E3A869";
    [Header("Toca")]
    public string corMoldura = "#E3A869";      // anel claro, como nos desenhos animados
    public string corParedeToca = "#7A4A24";
    public string corFundoToca = "#3A2314";

    public override string[] CoresToca => new[] { corMoldura, corParedeToca, corFundoToca };
    public override FormatoToca Formato => FormatoToca.Arco;
    public override float IrregularidadeMoldura => 0.03f;
    public override float CoberturaRelevo => 0.6f;
    public string[] coresCopa = { "#4CAF50", "#7ED957", "#3C9D3C" };


    private static readonly Vector2[] lugares =
    {
        new Vector2(0.18f, 0.84f), new Vector2(0.39f, 0.87f), new Vector2(0.61f, 0.87f), new Vector2(0.82f, 0.84f),
        new Vector2(0.10f, 0.60f), new Vector2(0.90f, 0.60f),
        new Vector2(0.10f, 0.36f), new Vector2(0.90f, 0.36f),
        new Vector2(0.17f, 0.12f), new Vector2(0.83f, 0.12f),
    };

    public override Vector2[] Lugares => lugares;
    public override TipoSuporte SuportePadrao => TipoSuporte.Buraco;
    public override TipoSuporte[] SuportesDisponiveis => new[] { TipoSuporte.Buraco, TipoSuporte.Galho, TipoSuporte.Nenhum };

    protected override void Construir()
    {
        Distancia = distancia;
        ConfigurarCeu(Paleta.Hex(corCeu), Paleta.Hex("#D6F1FF"), Paleta.Hex("#E6F5C8"), Paleta.Hex("#4E6E32"));
        CriarSol(Paleta.Hex("#FFF4DC"), 1.1f, 45f, 30f);

        MolduraVisivel(distancia, out var origem, out var rot, out var min, out var max);
        float alturaTela = max.y - min.y;
        float larguraTela = max.x - min.x;
        float cx = (min.x + max.x) * 0.5f;
        Vector3 longe = rot * Vector3.back; // direção que se afasta da câmera
        Vector3 frenteDoTronco = origem + rot * new Vector3(cx, 0f, 0f); // ponto da casca mais perto da câmera

        // --- raio: cresce até todos os raios da borda da tela (com folga) baterem na casca
        float raio = larguraTela * larguraTronco * 0.5f;
        float yMin = 0f, yMax = 0f, anguloVisivel = 30f;
        for (int k = 0; k < 60 && !CobreTela(frenteDoTronco + longe * raio, raio, out yMin, out yMax, out anguloVisivel); k++)
            raio *= 1.1f;

        // altura: da parte mais baixa à mais alta que aparece, com folga; as raízes (base alargada,
        // 18% de baixo da malha) ficam abaixo da tela para a casca visível ser toda igual
        float margem = alturaTela * 0.15f;
        float altura = (yMax - yMin + margem * 2f) / 0.82f;
        float baseY = yMax + margem - altura;

        // facetas: "faixasNaTela" faixas de casca na parte visível; arco com sobra para os lados
        float arco = Mathf.Min(360f, anguloVisivel * 2f * 1.3f + 4f);
        int lados = Mathf.Clamp(Mathf.RoundToInt(faixasNaTela * arco / (anguloVisivel * 2f)), 6, 120);
        if (lados % 2 == 1) lados++; // duas cores alternadas
        int aneisTotal = Mathf.Clamp(Mathf.RoundToInt(aneis * altura / alturaTela), 4, 48);
        // mantém a malha fina do tamanho de antes (≈ mesmo tamanho de célula), para os buracos ficarem bem formados
        float faceta = arco * Mathf.Deg2Rad * raio / lados;
        float celulaAlvo = larguraTela / (faixasNaTela * 6f);
        int subU = Mathf.Clamp(Mathf.RoundToInt(faceta / celulaAlvo), 2, subdivisaoLados);
        int subV = Mathf.Clamp(Mathf.RoundToInt(altura / aneisTotal / celulaAlvo), 2, subdivisaoAneis);

        var centroBase = frenteDoTronco + longe * raio;
        centroBase.y = baseY;
        var tronco = new GameObject("Tronco");
        tronco.transform.SetParent(transform, false);
        tronco.transform.position = centroBase;
        // o arco é gerado em volta do -X local: gira para ele ficar de frente para a câmera
        tronco.transform.rotation = Quaternion.LookRotation(Vector3.Cross(longe, Vector3.up), Vector3.up);
        var mats = new[] { Paleta.Mat(coresCasca[0]), Paleta.Mat(coresCasca[1 % coresCasca.Length]),
                           Paleta.Mat(corInteriorBuraco), Paleta.Mat(corBordaBuraco) };
        deformavel = SuperficieDeformavel.CriarTronco(tronco, raio, altura, lados, aneisTotal,
                                                      subU, subV, semente, mats, arco,
                                                      larguraTela * relevoCasca, larguraTela * tremorCasca);
        superficie = tronco.GetComponent<MeshCollider>();
    }

    /// <summary>
    /// Todos os raios da borda da tela (um pouco além dela) batem num cilindro vertical
    /// com esse eixo e raio? Devolve também a faixa de alturas e o ângulo visível (graus).
    /// </summary>
    private bool CobreTela(Vector3 eixo, float raio, out float yMin, out float yMax, out float angulo)
    {
        yMin = float.MaxValue; yMax = float.MinValue; angulo = 0f;
        Vector3 paraCamera = cam.transform.position - eixo; paraCamera.y = 0f;
        const int n = 8;
        for (int i = 0; i <= n; i++)
            for (int j = 0; j <= n; j++)
            {
                if (i > 0 && i < n && j > 0 && j < n) continue; // a projeção do cilindro é convexa: basta a borda
                float u = Mathf.LerpUnclamped(-folgaBordas, 1f + folgaBordas, i / (float)n);
                float v = Mathf.LerpUnclamped(-folgaBordas, 1f + folgaBordas, j / (float)n);
                var r = cam.ViewportPointToRay(new Vector3(u, v, 0f));
                float ox = r.origin.x - eixo.x, oz = r.origin.z - eixo.z;
                float dx = r.direction.x, dz = r.direction.z;
                float a = dx * dx + dz * dz;
                if (a < 1e-8f) return false;
                float b = 2f * (ox * dx + oz * dz), c = ox * ox + oz * oz - raio * raio;
                float disc = b * b - 4f * a * c;
                if (disc < 0f) return false;
                float t = (-b - Mathf.Sqrt(disc)) / (2f * a);
                if (t <= 0f) return false;
                var p = r.GetPoint(t);
                yMin = Mathf.Min(yMin, p.y); yMax = Mathf.Max(yMax, p.y);
                var radial = p - eixo; radial.y = 0f;
                angulo = Mathf.Max(angulo, Vector3.Angle(radial, paraCamera));
            }
        return true;
    }
}
