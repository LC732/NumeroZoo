using UnityEngine;

/// <summary>
/// Campo aberto low poly: gramado que sobe devagar até uma colina no fundo, montanhas azuladas
/// longe, nuvens e só detalhes pequenos (flores, pedrinhas, moitas baixas nas bordas).
/// Nada alto no meio, para os bichos ficarem à vista em cima dos suportes (pedra, toco, poste com ninho).
///
/// Diferente do Penhasco e do Tronco, aqui os bichos NÃO encostam numa superfície: ficam livres
/// no espaço, como nos cenários originais, e o suporte desce até o chão.
///
/// AJUSTES FINOS: mudar no Inspector durante o Play ([CenaPersonalizada] > Ambiente_Campo)
/// e botão direito no componente > "Reconstruir".
/// </summary>
public class AmbienteCampo : AmbienteProcedural
{
    [Header("Campo")]
    [Tooltip("Distância de referência (onde ficam os bichos do meio).")]
    public float distancia = 12f;
    [Tooltip("Altura da tela (0..1) onde fica o alto da colina do fundo.")]
    [Range(0.35f, 0.9f)] public float alturaHorizonte = 0.68f;
    [Tooltip("Ondulação do gramado, em fração da largura da tela.")]
    [Range(0f, 0.1f)] public float ondulacao = 0.025f;
    [Tooltip("Altura padrão do suporte nos lugares sugeridos, em fração da altura da tela.")]
    [Range(0.02f, 0.25f)] public float alturaSuporte = 0.07f;
    [Tooltip("Malha do chão (colunas × linhas).")]
    public int colunas = 34;
    public int linhas = 26;
    public int semente = 11;

    [Header("Cores")]
    public string corCeu = "#8ED3F5";
    public string[] coresGrama = { "#7CC94F", "#6BBF45", "#8ED35A", "#74C24C" };
    public string[] coresMontanha = { "#86BCA6", "#9CCAB8", "#7AAE9E" };
    public string[] coresMoita = { "#4FA63F", "#5DB84A" };
    public string[] coresFlor = { "#FF6B8B", "#FFD93D", "#FFFFFF", "#B98CFF", "#FF9F45" };
    public string corPedrinha = "#A7ADB2";

    private static readonly Vector2[] lugares =
    {
        new Vector2(0.20f, 0.55f), new Vector2(0.40f, 0.59f), new Vector2(0.60f, 0.59f), new Vector2(0.80f, 0.55f),
        new Vector2(0.10f, 0.42f), new Vector2(0.90f, 0.42f),
        new Vector2(0.12f, 0.26f), new Vector2(0.88f, 0.26f),
        new Vector2(0.20f, 0.10f), new Vector2(0.80f, 0.10f),
    };

    public override Vector2[] Lugares => lugares;
    public override TipoSuporte SuportePadrao => TipoSuporte.Pedra;
    public override TipoSuporte[] SuportesDisponiveis =>
        new[] { TipoSuporte.Pedra, TipoSuporte.Toco, TipoSuporte.PosteNinho, TipoSuporte.Nenhum };
    public override bool EncaixaNaSuperficie => false;

    // sem tocas aqui (só para cumprir o contrato da base)
    public override string[] CoresToca => new[] { "#888888", "#555555", "#222222" };
    public override float IrregularidadeMoldura => 0f;
    public override float CoberturaRelevo => 0f;

    // ---- referencial: olho da câmera, "frente" no chão e "direita"
    private Vector3 olho, frente, direita;
    private float chaoY, inicioMorro, distMorro, alturaMorro, fimChao;
    private float ondAbs, telaPorDistancia, larguraPorDistancia;
    private Vector2 desloc;

    protected override void Construir()
    {
        Distancia = distancia;
        ConfigurarCeu(Paleta.Hex(corCeu), Paleta.Hex("#D8F0FF"), Paleta.Hex("#EAF6D0"), Paleta.Hex("#5A7A3A"));
        CriarSol(Paleta.Hex("#FFF4DC"), 1.15f, 40f, 30f);
        DesligarColisoresBase(transform.parent); // o chão daqui é o único onde os suportes apoiam

        MolduraVisivel(distancia, out _, out _, out var min, out var max);
        telaPorDistancia = (max.y - min.y) / distancia;
        larguraPorDistancia = (max.x - min.x) / distancia;
        ondAbs = (max.x - min.x) * ondulacao;
        var rnd = new System.Random(semente);
        desloc = new Vector2((float)rnd.NextDouble() * 100f, (float)rnd.NextDouble() * 100f);

        olho = cam.transform.position;
        frente = cam.transform.forward; frente.y = 0f;
        frente = frente.sqrMagnitude < 1e-4f ? Vector3.forward : frente.normalized;
        direita = Vector3.Cross(Vector3.up, frente);

        // --- altura do chão: a borda de baixo da tela encosta nele perto da câmera
        var baixo = cam.ViewportPointToRay(new Vector3(0.5f, 0f, 0f));
        float hb = Vector3.Dot(baixo.direction, frente);
        chaoY = baixo.direction.y < -0.05f && hb > 0.05f
            ? olho.y + baixo.direction.y / hb * (distancia * 0.4f)
            : olho.y - distancia * 0.3f;

        // --- colina: o alto dela aparece na altura "alturaHorizonte" da tela
        inicioMorro = distancia * 1.1f;
        distMorro = distancia * 3f;
        fimChao = distMorro * 1.9f;
        var raioHorizonte = cam.ViewportPointToRay(new Vector3(0.5f, alturaHorizonte, 0f));
        float hh = Vector3.Dot(raioHorizonte.direction, frente);
        float yNoMorro = hh > 0.05f ? olho.y + raioHorizonte.direction.y / hh * distMorro : chaoY + distancia * 0.3f;
        alturaMorro = Mathf.Max(distancia * 0.05f, yNoMorro - chaoY);

        CriarChao(rnd);
        CriarMontanhas(rnd);
        CriarNuvens(rnd);
        CriarDetalhes(rnd);
    }

    // ------------------------------------------------------------------ relevo

    private Vector3 Mundo(float x, float f, float y) => new Vector3(olho.x, 0f, olho.z) + direita * x + frente * f + Vector3.up * y;

    /// <summary>Altura (mundo) do chão em (x lateral, f para frente).</summary>
    private float Altura(float x, float f)
    {
        float subida = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(inicioMorro, distMorro, f));
        float desce = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(distMorro, fimChao, f)) * 0.35f;
        float variacao = 0.8f + 0.4f * MalhaLowPoly.Ruido(x * 0.03f + desloc.x, 3.7f + desloc.y, 2);
        float ond = (MalhaLowPoly.Ruido(x * 0.08f + desloc.x, f * 0.08f + desloc.y, 2) - 0.5f) * 2f * ondAbs;
        return chaoY + alturaMorro * (subida - desce) * variacao + ond * (0.35f + 0.65f * subida);
    }

    private float AlturaEm(Vector3 p)
    {
        Vector3 d = p - olho;
        return Altura(Vector3.Dot(d, direita), Vector3.Dot(d, frente));
    }

    /// <summary>
    /// Ponto do raio da tela que fica "fracaoTela" (da altura da tela, naquela distância) acima do chão.
    /// 0 = no chão. Se o raio passa por cima da colina, devolve o ponto na distância de referência.
    /// </summary>
    private Vector3 PontoAcimaDoChao(Vector2 viewport, float fracaoTela)
    {
        var r = cam.ViewportPointToRay(new Vector3(viewport.x, viewport.y, 0f));
        float passo = distancia * 0.04f;
        float anterior = cam.nearClipPlane + 0.1f;
        for (float t = anterior; t < fimChao * 1.2f; t += passo)
        {
            if (Folga(r, t, fracaoTela) > 0f) { anterior = t; continue; }
            float a = anterior, b = t;
            for (int i = 0; i < 16; i++)
            {
                float m = (a + b) * 0.5f;
                if (Folga(r, m, fracaoTela) > 0f) a = m; else b = m;
            }
            return r.GetPoint(b);
        }
        return r.GetPoint(distancia);
    }

    private float Folga(Ray r, float t, float fracaoTela)
    {
        var p = r.GetPoint(t);
        float distanciaCamera = Vector3.Dot(p - olho, cam.transform.forward);
        return p.y - AlturaEm(p) - fracaoTela * telaPorDistancia * Mathf.Max(0f, distanciaCamera);
    }

    /// <summary>Lugares dos bichos: um pouco acima do chão, para o suporte aparecer embaixo.</summary>
    public override Vector3 PontoNaTela(Vector2 viewport) => PontoAcimaDoChao(viewport, alturaSuporte);

    // ------------------------------------------------------------------ peças

    private void CriarChao(System.Random rnd)
    {
        float inicio = Mathf.Max(cam.nearClipPlane + 0.5f, distancia * 0.12f);
        var g = new Vector3[colunas + 1, linhas + 1];
        for (int j = 0; j <= linhas; j++)
        {
            // mais linhas perto (onde o chão aparece maior)
            float f = inicio + (fimChao - inicio) * Mathf.Pow(j / (float)linhas, 1.6f);
            float meiaLargura = f * larguraPorDistancia * 0.75f + distancia * 0.6f;
            for (int i = 0; i <= colunas; i++)
            {
                float s = i / (float)colunas * 2f - 1f;
                float jx = (i > 0 && i < colunas) ? ((float)rnd.NextDouble() - 0.5f) * 0.6f : 0f;
                float jf = (j > 0 && j < linhas) ? ((float)rnd.NextDouble() - 0.5f) * 0.5f : 0f;
                float x = (s + jx / colunas) * meiaLargura;
                float ff = f + jf * (fimChao - inicio) / linhas * 0.5f;
                g[i, j] = Mundo(x, ff, Altura(x, ff));
            }
        }

        // malha no espaço local do objeto "Chao" (na origem do mundo, sem rotação)
        var c = new MalhaLowPoly.Construtor(coresGrama.Length);
        for (int j = 0; j < linhas; j++)
            for (int i = 0; i < colunas; i++)
            {
                Vector3 a = g[i, j], b = g[i + 1, j], d = g[i, j + 1], e = g[i + 1, j + 1];
                var meio = (a + e) * 0.5f;
                float n = MalhaLowPoly.Ruido(meio.x * 0.06f + desloc.y, meio.z * 0.06f + desloc.x, 2);
                int cor1 = Mathf.Clamp(Mathf.FloorToInt(n * coresGrama.Length * 1.3f - 0.15f * coresGrama.Length), 0, coresGrama.Length - 1);
                int cor2 = (cor1 + (rnd.NextDouble() < 0.3 ? 1 : 0)) % coresGrama.Length;
                if (((i + j) & 1) == 0)
                {
                    c.Tri(a, d, e, Vector3.up, cor1);
                    c.Tri(a, e, b, Vector3.up, cor2);
                }
                else
                {
                    c.Tri(a, d, b, Vector3.up, cor1);
                    c.Tri(b, d, e, Vector3.up, cor2);
                }
            }

        var chao = CriarPeca("Chao", c.Gerar("Chao"), Paleta.Mats(coresGrama));
        chao.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        var col = chao.AddComponent<MeshCollider>();
        col.sharedMesh = chao.GetComponent<MeshFilter>().sharedMesh;
    }

    private void CriarMontanhas(System.Random rnd)
    {
        // atrás da colina, só os picos aparecem
        for (int i = 0; i < 6; i++)
        {
            float f = fimChao * (1.0f + (float)rnd.NextDouble() * 0.5f);
            float meia = f * larguraPorDistancia * 0.6f;
            float x = Mathf.Lerp(-meia, meia, (i + 0.5f) / 6f) + ((float)rnd.NextDouble() - 0.5f) * meia * 0.2f;
            float largura = f * larguraPorDistancia * (0.25f + (float)rnd.NextDouble() * 0.15f);
            float altura = alturaMorro * (1.1f + (float)rnd.NextDouble() * 0.7f) + distancia * 0.4f;
            var m = CriarPeca("Montanha", MalhaLowPoly.Prisma(5 + i % 3, 1f, 0.08f, 0.2f, 70 + i),
                              Paleta.Mat(coresMontanha[i % coresMontanha.Length]));
            m.transform.SetPositionAndRotation(Mundo(x, f, chaoY), Quaternion.Euler(0f, (float)rnd.NextDouble() * 360f, 0f));
            m.transform.localScale = new Vector3(largura, altura, largura * 0.8f);
            SemSombra(m);
        }
    }

    private void CriarNuvens(System.Random rnd)
    {
        for (int i = 0; i < 4; i++)
        {
            var r = cam.ViewportPointToRay(new Vector3(0.12f + i * 0.25f + ((float)rnd.NextDouble() - 0.5f) * 0.08f,
                                                       0.83f + (float)rnd.NextDouble() * 0.1f, 0f));
            float t = distMorro * (1.2f + (float)rnd.NextDouble() * 0.4f);
            float s = t * larguraPorDistancia * (0.07f + (float)rnd.NextDouble() * 0.04f);
            var n = CriarPeca("Nuvem", MalhaLowPoly.Rocha(50 + i, 0.15f), Paleta.Mat(i % 2 == 0 ? "#FFFFFF" : "#EEF8FF"));
            n.transform.SetPositionAndRotation(r.GetPoint(t), Quaternion.LookRotation(frente));
            n.transform.localScale = new Vector3(s, s * 0.35f, s * 0.5f);
            SemSombra(n);
        }
    }

    private void CriarDetalhes(System.Random rnd)
    {
        float topo = alturaHorizonte - 0.04f;

        // flores pequenas espalhadas
        for (int i = 0; i < 40; i++)
        {
            var vp = new Vector2((float)rnd.NextDouble(), (float)rnd.NextDouble() * topo);
            var p = PontoAcimaDoChao(vp, 0f);
            float s = Vector3.Distance(p, olho) * telaPorDistancia * 0.008f;
            var flor = CriarPeca("Flor", MalhaLowPoly.Rocha(100 + i, 0.2f), Paleta.Mat(coresFlor[i % coresFlor.Length]));
            flor.transform.position = p + Vector3.up * s * 0.3f;
            flor.transform.localScale = new Vector3(s, s * 0.6f, s);
            SemSombra(flor);
        }

        // pedrinhas
        for (int i = 0; i < 10; i++)
        {
            var vp = new Vector2((float)rnd.NextDouble(), (float)rnd.NextDouble() * topo);
            var p = PontoAcimaDoChao(vp, 0f);
            float s = Vector3.Distance(p, olho) * telaPorDistancia * 0.014f;
            var pd = CriarPeca("Pedrinha", MalhaLowPoly.Rocha(140 + i, 0.3f), Paleta.Mat(corPedrinha));
            pd.transform.SetPositionAndRotation(p, Quaternion.Euler(0f, (float)rnd.NextDouble() * 360f, 0f));
            pd.transform.localScale = new Vector3(s, s * 0.55f, s * 0.8f);
        }

        // moitas baixas só nas beiradas da tela
        for (int i = 0; i < 8; i++)
        {
            float x = i % 2 == 0 ? (float)rnd.NextDouble() * 0.07f : 1f - (float)rnd.NextDouble() * 0.07f;
            var vp = new Vector2(x, 0.05f + (float)rnd.NextDouble() * (topo - 0.1f));
            var p = PontoAcimaDoChao(vp, 0f);
            float s = Vector3.Distance(p, olho) * telaPorDistancia * (0.035f + (float)rnd.NextDouble() * 0.02f);
            var m = CriarPeca("Moita", MalhaLowPoly.Rocha(160 + i, 0.3f), Paleta.Mat(coresMoita[i % coresMoita.Length]));
            m.transform.SetPositionAndRotation(p, Quaternion.Euler(0f, (float)rnd.NextDouble() * 360f, 0f));
            m.transform.localScale = new Vector3(s, s * 0.6f, s);
        }
    }

    private static void SemSombra(GameObject go)
    {
        var mr = go.GetComponent<MeshRenderer>();
        if (mr != null) mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }
}
