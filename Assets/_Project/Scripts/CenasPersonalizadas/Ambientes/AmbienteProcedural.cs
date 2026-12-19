using UnityEngine;

/// <summary>
/// Ambiente gerado por código, montado na frente da câmera da cena-base.
/// A cena-base continua fornecendo câmera, silhueta, sons, menus e servidor de visão;
/// só o cenário 3D dela é escondido. O usuário não edita o ambiente: só posiciona os bichos,
/// que ficam encaixados na superfície (paredão/tronco).
///
/// Para ajustes finos, os números de cada ambiente ficam no topo de AmbientePenhasco/AmbienteTronco.
/// </summary>
public abstract class AmbienteProcedural : MonoBehaviour
{
    public const string Penhasco = "Penhasco";
    public const string Tronco = "Tronco";
    public const string Campo = "Campo";

    /// <summary>
    /// true = os bichos encostam na superfície (paredão/tronco) e "Frente/Trás" só os tira da toca.
    /// false = ficam livres no espaço, como nos cenários originais (Campo), e o suporte desce até o chão.
    /// </summary>
    public virtual bool EncaixaNaSuperficie => true;

    protected Camera cam;
    protected Collider superficie;
    /// <summary>Malha onde os buracos são abertos (deformação). Pode ser null.</summary>
    protected SuperficieDeformavel deformavel;

    [Header("Tocas (buraco aberto na malha + moldura)")]
    [Tooltip("Espaço livre de cada lado do bicho, em fração do maior lado dele.")]
    public float folgaLados = 0.35f;
    [Tooltip("Espaço livre acima da cabeça, em fração do maior lado do bicho.")]
    public float folgaCima = 0.4f;
    [Tooltip("Espaço livre atrás do bicho, em fração do maior lado dele.")]
    public float folgaTras = 0.4f;
    [Tooltip("Quanto a frente do bicho fica para dentro da boca da toca, em fração do maior lado.")]
    public float recuoFrente = 0.06f;
    [Tooltip("Largura da moldura, em fração do tamanho da boca.")]
    public float larguraMoldura = 0.28f;
    [Tooltip("Quanto a moldura sai da superfície, em fração do maior lado do bicho.")]
    public float salienciaMoldura = 0.1f;
    [Tooltip("Toca em arco (Tronco): multiplica o tamanho do arco e da cúpula.")]
    [Range(0.7f, 1.6f)] public float escalaArco = 1f;
    [Tooltip("Toca em arco: largura da borda, em fração do maior raio do arco.")]
    [Range(0.03f, 0.4f)] public float larguraBordaArco = 0.1f;

    /// <summary>Cores da toca: moldura, paredes internas, fundo.</summary>
    public abstract string[] CoresToca { get; }
    /// <summary>Irregularidade da borda externa da moldura (0 = lisa, 0.15 = pedregosa).</summary>
    public abstract float IrregularidadeMoldura { get; }
    /// <summary>Quanto a moldura entra na superfície por trás, para cobrir o relevo/curvatura.</summary>
    public abstract float CoberturaRelevo { get; }

    /// <summary>Medidas de uma toca para um bicho (tudo em unidades do mundo).</summary>
    public enum FormatoToca { Tunel, Arco }

    /// <summary>Tunel = aro + túnel reto (Penhasco). Arco = boca em meio círculo e cúpula (Tronco).</summary>
    public virtual FormatoToca Formato => FormatoToca.Tunel;

    public struct MedidasToca
    {
        public float rxTubo, ryTubo;     // meia largura/altura do túnel onde o bicho fica
        public float rxFora, ryFora;     // meia largura/altura externa da moldura
        public float profundidade;       // até o fundo (placa do fundo)
        public float alturaCentro;       // do pé do bicho até o centro do túnel
        public float recuoModelo;        // centro do bicho em relação à boca (negativo = para dentro)
        public float saliencia;          // quanto a moldura sai da superfície
    }

    /// <summary>Distância da câmera até a superfície onde os bichos ficam.</summary>
    public float Distancia { get; protected set; } = 12f;

    /// <summary>Lugares sugeridos para os 10 animais (coordenadas de tela 0..1), em volta da criança.</summary>
    public abstract Vector2[] Lugares { get; }

    public abstract TipoSuporte SuportePadrao { get; }
    public abstract TipoSuporte[] SuportesDisponiveis { get; }

    // ------------------------------------------------------------------ criação

    public static AmbienteProcedural Criar(string tipo, Transform pai, Camera camera)
    {
        if (camera == null || string.IsNullOrEmpty(tipo)) return null;

        var go = new GameObject("Ambiente_" + tipo);
        go.transform.SetParent(pai, false);

        AmbienteProcedural a;
        switch (tipo)
        {
            case Penhasco: a = go.AddComponent<AmbientePenhasco>(); break;
            case Tronco: a = go.AddComponent<AmbienteTronco>(); break;
            case Campo: a = go.AddComponent<AmbienteCampo>(); break;
            default:
                Debug.LogWarning($"Ambiente desconhecido: {tipo}");
                Destroy(go);
                return null;
        }

        a.cam = camera;
        a.EsconderCenarioBase(pai);
        a.Construir();
        Physics.SyncTransforms(); // para os raycasts do encaixe enxergarem o colisor novo já
        return a;
    }

    protected abstract void Construir();

    /// <summary>Refaz o ambiente com os valores atuais do Inspector (para ajustes finos durante o Play).</summary>
    [ContextMenu("Reconstruir")]
    public void Reconstruir()
    {
        for (int i = transform.childCount - 1; i >= 0; i--) DestroyImmediate(transform.GetChild(i).gameObject);
        superficie = null;
        deformavel = null;
        Construir();
        Physics.SyncTransforms();
        foreach (var a in FindObjectsByType<AcessorioModelo>(FindObjectsSortMode.None)) a.Atualizar();
    }

    // ------------------------------------------------------------------ encaixe na superfície

    /// <summary>Ponto da superfície na direção da câmera para "alvo" (o que fica atrás dele).</summary>
    public bool PontoDaSuperficie(Vector3 alvo, out Vector3 ponto, out Vector3 normal)
    {
        Vector3 origem = cam.transform.position;
        var raio = new Ray(origem, (alvo - origem).normalized);
        if (superficie != null && superficie.Raycast(raio, out var hit, 2000f))
        {
            ponto = hit.point;
            normal = hit.normal;
            return true;
        }
        ponto = raio.GetPoint(Distancia);
        normal = -cam.transform.forward;
        return false;
    }

    /// <summary>Ponto da superfície em uma posição da tela (0..1).</summary>
    public virtual Vector3 PontoNaTela(Vector2 viewport)
    {
        var raio = cam.ViewportPointToRay(new Vector3(viewport.x, viewport.y, 0f));
        if (superficie != null && superficie.Raycast(raio, out var hit, 2000f)) return hit.point;
        return raio.GetPoint(Distancia);
    }

    /// <summary>Medidas da toca para um bicho de largura × profundidade × altura.</summary>
    public MedidasToca CalcularToca(float largura, float profundidade, float altura)
    {
        // Largura e profundidade: o maior dos dois, para o bicho caber girado para qualquer lado.
        float lado = Mathf.Max(largura, profundidade);
        float maior = Mathf.Max(lado, altura);
        var t = new MedidasToca();
        if (Formato == FormatoToca.Arco)
        {
            // Cúpula (quarto de elipsoide) com o chão no pé do bicho, dimensionada pelo que a câmera vê:
            // - largura: o bicho e uma folga de cada lado;
            // - altura: o arco, na direção da lateral do bicho, ainda passa acima da cabeça com folga;
            // - fundo: o miolo do corpo (não os cantos da "caixa", que bicho de verdade não tem) cabe dentro.
            // As folgas aqui são metade das do túnel: a cúpula já sobra naturalmente no meio.
            float meio = lado * 0.5f, frenteA = recuoFrente * maior, tras = frenteA + lado;
            float rx = (meio + folgaLados * 0.5f * maior) * 1.25f;
            float q = Mathf.Clamp01(meio / rx);
            float ry = (altura + folgaCima * 0.5f * maior) / Mathf.Sqrt(1f - q * q);
            float ocupado = Sq(meio * 0.7f / rx) + Sq(altura * 0.75f / ry);
            float d = (tras + folgaTras * 0.5f * maior) / Mathf.Sqrt(Mathf.Max(0.2f, 1f - ocupado));
            t.rxTubo = rx * escalaArco;
            t.ryTubo = ry * escalaArco;
            t.profundidade = d * escalaArco;
            t.alturaCentro = 0f;                          // a "boca" de referência fica no chão
            t.recuoModelo = -(frenteA + meio);
            t.saliencia = salienciaMoldura * maior;
            float aroA = larguraMoldura * Mathf.Max(t.rxTubo, t.ryTubo);
            t.rxFora = t.rxTubo + aroA;
            t.ryFora = t.ryTubo + aroA;
            return t;
        }
        t.rxTubo = lado * 0.5f + folgaLados * maior;
        t.ryTubo = (altura + folgaCima * maior) * 0.5f;     // chão do túnel = pé do bicho
        t.alturaCentro = t.ryTubo;
        float aro = larguraMoldura * Mathf.Max(t.rxTubo, t.ryTubo);
        t.rxFora = t.rxTubo + aro;
        t.ryFora = t.ryTubo + aro;
        float frente = recuoFrente * maior;
        t.recuoModelo = -(frente + lado * 0.5f);
        t.profundidade = frente + lado + folgaTras * maior;
        t.saliencia = salienciaMoldura * maior;
        return t;
    }

    private static float Sq(float x) => x * x;

    // Arco: a casca é recortada no formato da boca (sem afundar)
    private const float CentroDeformArco = 0.4f; // centro usado para traçar a borda em volta do arco

    /// <summary>
    /// Malha da toca, já no espaço local da boca (posicionar em "boca", olhando para "fora").
    /// No formato Arco, o aro é colado na superfície real em volta — por isso é refeito a cada movimento.
    /// </summary>
    public Mesh MalhaToca(MedidasToca t, Vector3 boca, Vector3 fora, int semente)
    {
        if (Formato == FormatoToca.Tunel)
            return MalhaLowPoly.Moldura(t.rxTubo, t.ryTubo, t.rxFora, t.ryFora, t.profundidade,
                t.saliencia, CoberturaRelevo, IrregularidadeMoldura, semente);

        var rot = RotacaoToca(fora);
        float cy = CentroDeformArco * t.ryTubo;
        float aro = larguraBordaArco * Mathf.Max(t.rxTubo, t.ryTubo);
        float alcance = (t.profundidade + t.rxFora + t.ryFora) * 4f;

        float SuperficieZ(float x, float y)
        {
            Vector3 p = boca + rot * new Vector3(x, y, 0f);
            var r = new Ray(p + fora * alcance, -fora);
            if (superficie != null && superficie.Raycast(r, out var hit, alcance * 2f))
                return Vector3.Dot(hit.point - boca, fora);
            return 0f;
        }
        // o corte da casca segue exatamente a linha do arco: a borda não precisa cobrir nada além dela
        float MinimoFora(Vector2 d) => 0f;
        return MalhaLowPoly.Arco(t.rxTubo, t.ryTubo, t.profundidade, t.saliencia, aro, cy,
                                 MinimoFora, SuperficieZ, IrregularidadeMoldura, semente);
    }

    public static Quaternion RotacaoToca(Vector3 fora)
    {
        var cima = Vector3.ProjectOnPlane(Vector3.up, fora);
        cima = cima.sqrMagnitude < 1e-4f ? Vector3.up : cima.normalized;
        return Quaternion.LookRotation(fora, cima);
    }

    /// <summary>Ponto da superfície "atrás" de p, seguindo a direção da superfície (não a da câmera).</summary>
    public bool PontoPorNormal(Vector3 p, out Vector3 ponto, out Vector3 fora)
    {
        fora = deformavel != null ? deformavel.DirecaoFora(p) : -cam.transform.forward;
        var raio = new Ray(p + fora * 200f, -fora);
        if (superficie != null && superficie.Raycast(raio, out var hit, 400f))
        {
            ponto = hit.point;
            return true;
        }
        ponto = p;
        return false;
    }

    /// <summary>Centro da boca da toca (na superfície) e direção para fora, para um bicho com o pé em "pe".</summary>
    public MedidasToca GeometriaToca(Vector3 pe, float largura, float profundidade, float altura,
                                     out Vector3 centroBoca, out Vector3 fora)
    {
        var t = CalcularToca(largura, profundidade, altura);
        PontoPorNormal(pe + Vector3.up * t.alturaCentro, out centroBoca, out fora);
        return t;
    }

    /// <summary>
    /// Posição do pivô (centro da base) do bicho na superfície, na mesma direção de tela em que foi colocado.
    /// dentro = true: dentro da toca (atrás da superfície, com folga em volta).
    /// </summary>
    public Vector3 Encaixar(Vector3 pivoMundo, float largura, float altura, float profundidade,
                            float afastamento = 0f, bool dentro = false)
    {
        if (!EncaixaNaSuperficie) return pivoMundo;
        Vector3 centro = pivoMundo + Vector3.up * altura * 0.5f;
        if (!PontoDaSuperficie(centro, out var s, out var n)) return pivoMundo;
        afastamento = Mathf.Max(0f, afastamento);

        if (dentro)
        {
            // A coluna vem da linha da câmera (o bicho continua sob o cursor);
            // a profundidade vem da boca da toca, para ficar sempre no mesmo lugar dentro dela.
            var peNaSuperficie = new Vector3(s.x, pivoMundo.y, s.z);
            var t = GeometriaToca(peNaSuperficie, largura, profundidade, altura, out var boca, out var fora);
            Vector3 novoCentro = boca + Vector3.up * (altura * 0.5f - t.alturaCentro) + fora * (t.recuoModelo + afastamento);
            return novoCentro - Vector3.up * altura * 0.5f;
        }

        var nHoriz = new Vector3(n.x, 0f, n.z);
        nHoriz = nHoriz.sqrMagnitude < 1e-4f ? -cam.transform.forward : nHoriz.normalized;
        Vector3 c = s + nHoriz * (Mathf.Max(largura, profundidade) * 0.5f + 0.04f + afastamento);
        return c - Vector3.up * altura * 0.5f;
    }

    // ------------------------------------------------------------------ tocas: deformação + moldura

    /// <summary>
    /// Abre (ou move) a toca de um bicho na malha e devolve onde a moldura deve ficar.
    /// A malha afunda além do fundo da toca e a subida das paredes fica escondida atrás da moldura,
    /// então nenhuma faceta torta aparece.
    /// </summary>
    public MedidasToca DefinirBuraco(object chave, Vector3 pe, float largura, float profundidade, float altura,
                                     out Vector3 centroBoca, out Vector3 fora)
    {
        var t = GeometriaToca(pe, largura, profundidade, altura, out centroBoca, out fora);
        if (deformavel == null) return t;

        var uv = deformavel.ParaSuperficie(centroBoca);
        if (Formato == FormatoToca.Arco)
        {
            // sem deformação: a casca só é recortada no formato exato da boca; a cúpula aparece pelo vão
            deformavel.DefinirBuraco(chave, new SuperficieDeformavel.Buraco
            {
                centro = uv,
                rx = t.rxTubo,
                ry = t.ryTubo,
                corteArco = true
            });
            return t;
        }
        // Raio da deformação um pouco maior que o túnel: a "subida" acontece embaixo da moldura.
        float escala = 1f / 0.95f;
        deformavel.DefinirBuraco(chave, new SuperficieDeformavel.Buraco
        {
            centro = uv,
            rx = t.rxTubo * escala,
            ry = t.ryTubo * escala,
            profundidade = t.profundidade + 0.3f * Mathf.Max(t.rxTubo, t.ryTubo),
            borda = 0f,
            inicioQueda = 0.97f,
            fimQueda = 1.12f,
            // relevo dentro da área da moldura fica atrás da frente dela
            raioAplanar = 0.95f * Mathf.Min(t.rxFora / t.rxTubo, t.ryFora / t.ryTubo),
            limiteFora = deformavel.AlturaFora(centroBoca) + t.saliencia * 0.5f
        });
        return t;
    }

    public void RemoverBuraco(object chave)
    {
        if (deformavel != null) deformavel.RemoverBuraco(chave);
    }

    // ------------------------------------------------------------------ utilidades para os ambientes

    /// <summary>Esconde o cenário 3D da cena-base (mantém UI, sons, scripts e a câmera).</summary>
    private void EsconderCenarioBase(Transform ignorar)
    {
        foreach (var r in FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (r == null || r.transform.IsChildOf(ignorar)) continue;
            if (r.GetComponentInParent<Canvas>(true) != null) continue;
            if (r.GetComponentInParent<ManterNoAmbiente>(true) != null) continue;
            string nome = r.gameObject.name.ToLowerInvariant();
            if (nome.Contains("silhu") || nome.Contains("silhouette") || nome.Contains("webcam")) continue;
            r.enabled = false;
        }

        foreach (var t in FindObjectsByType<Terrain>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            t.drawHeightmap = false;
            t.drawTreesAndFoliage = false;
        }

        foreach (var luz in FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (!luz.transform.IsChildOf(ignorar)) luz.enabled = false;

        RenderSettings.fog = false;
    }

    /// <summary>
    /// Desliga os colisores sólidos do cenário-base escondido (fora de "ignorar"), para os suportes
    /// apoiarem no chão do ambiente e não num terreno invisível da cena hospedeira.
    /// </summary>
    protected void DesligarColisoresBase(Transform ignorar)
    {
        foreach (var c in FindObjectsByType<Collider>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (c == null || c.isTrigger) continue;
            if (ignorar != null && c.transform.IsChildOf(ignorar)) continue;
            if (c.GetComponentInParent<ModeloInstanciado>(true) != null) continue;
            if (c.GetComponentInParent<ManterNoAmbiente>(true) != null) continue;
            c.enabled = false;
        }
    }

    protected void ConfigurarCeu(Color ceu, Color luzCeu, Color luzHorizonte, Color luzChao)
    {
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = ceu;
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = luzCeu;
        RenderSettings.ambientEquatorColor = luzHorizonte;
        RenderSettings.ambientGroundColor = luzChao;
        DynamicGI.UpdateEnvironment();
    }

    /// <summary>Sol vindo de cima e um pouco de lado, iluminando a frente da superfície.</summary>
    protected void CriarSol(Color cor, float intensidade, float inclinacao, float desvioLateral)
    {
        var go = new GameObject("Sol");
        go.transform.SetParent(transform, false);
        var luz = go.AddComponent<Light>();
        luz.type = LightType.Directional;
        luz.color = cor;
        luz.intensity = intensidade;
        luz.shadows = LightShadows.Soft;
        go.transform.rotation = Quaternion.Euler(inclinacao, YawCamera + desvioLateral, 0f);
    }

    protected float YawCamera
    {
        get
        {
            var f = cam.transform.forward; f.y = 0f;
            return f.sqrMagnitude < 1e-4f ? 0f : Quaternion.LookRotation(f).eulerAngles.y;
        }
    }

    /// <summary>
    /// Plano vertical de frente para a câmera, a "distancia" dela.
    /// Devolve o ponto de origem no plano, a orientação (local +Z = na direção da câmera)
    /// e os limites do que a câmera enxerga nesse plano (em coordenadas locais X/Y).
    /// </summary>
    protected void MolduraVisivel(float distancia, out Vector3 origem, out Quaternion orientacao,
                                  out Vector2 minimo, out Vector2 maximo)
    {
        Vector3 frente = cam.transform.forward; frente.y = 0f;
        frente = frente.sqrMagnitude < 1e-4f ? Vector3.forward : frente.normalized;
        origem = cam.transform.position + frente * distancia;
        orientacao = Quaternion.LookRotation(-frente, Vector3.up);

        var plano = new Plane(-frente, origem);
        var direita = orientacao * Vector3.right;
        minimo = new Vector2(float.MaxValue, float.MaxValue);
        maximo = new Vector2(float.MinValue, float.MinValue);

        foreach (var vp in new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1),
                                   new Vector2(0.5f, 0), new Vector2(0.5f, 1) })
        {
            var raio = cam.ViewportPointToRay(new Vector3(vp.x, vp.y, 0f));
            Vector3 p = plano.Raycast(raio, out float t) ? raio.GetPoint(t) : raio.GetPoint(distancia * 3f);
            var local = new Vector2(Vector3.Dot(p - origem, direita), p.y - origem.y);
            minimo = Vector2.Min(minimo, local);
            maximo = Vector2.Max(maximo, local);
        }
    }

    protected GameObject CriarPeca(string nome, Mesh malha, Material[] materiais, Transform pai = null)
    {
        var go = new GameObject(nome);
        go.transform.SetParent(pai != null ? pai : transform, false);
        go.AddComponent<MeshFilter>().sharedMesh = malha;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterials = materiais;
        return go;
    }

    protected GameObject CriarPeca(string nome, Mesh malha, Material material, Transform pai = null) =>
        CriarPeca(nome, malha, new[] { material }, pai);
}
