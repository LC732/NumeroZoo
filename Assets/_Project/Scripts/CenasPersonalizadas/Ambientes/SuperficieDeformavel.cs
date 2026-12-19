using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Superfície (paredão plano ou tronco cilíndrico) cuja malha é DEFORMADA para abrir tocas de verdade:
/// os vértices dentro de cada buraco são empurrados para dentro da superfície, formando um nicho
/// com fundo e paredes, onde o bicho entra inteiro. É a mesma técnica das crateras/escavações em
/// terrenos de jogos (deslocamento de vértices), feita em tempo de execução.
///
/// Truque para manter o visual low poly: a forma grosseira (relevo, sulcos da casca) é calculada numa
/// grade grossa, e a grade fina usada na deformação é INTERPOLADA em cima dos triângulos grossos.
/// Assim, fora dos buracos, os triângulos finos ficam no mesmo plano dos grossos e as facetas
/// continuam grandes; só dentro dos buracos a malha fina aparece.
///
/// O colisor usa a superfície SEM deformação: é nela que o encaixe dos bichos e dos buracos se apoia.
/// </summary>
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class SuperficieDeformavel : MonoBehaviour
{
    public struct Buraco
    {
        public Vector2 centro;        // coordenadas da superfície (u = ao longo, v = altura), em unidades
        public float rx, ry;          // meia largura e meia altura da boca
        public float profundidade;    // quanto entra na superfície
        public float borda;           // altura do "lábio" em volta (0 = sem)
        // Onde a parede começa e termina de "subir" de volta (em fração do raio da boca).
        // Com moldura, a subida fica escondida atrás dela (ex.: 0.95 a 1.05).
        public float inicioQueda, fimQueda;
        // Aplainar: até "raioAplanar" (fração da boca), nada da superfície pode ficar mais para fora
        // que "limiteFora" (assim o relevo não fura a moldura). 0 = desligado.
        public float raioAplanar, limiteFora;
        // CORTE em arco (sem deformação): os triângulos dentro da boca (meio círculo de raios rx × ry com
        // chão reto em "centro") são tirados, e os vértices da beirada são puxados exatamente para a
        // linha do arco. O resto da superfície não se mexe. "profundidade" etc. são ignorados.
        public bool corteArco;
    }

    // ---- grade fina
    private int nu, nv;
    private bool fechadaEmU;          // cilindro completo: a última coluna liga na primeira
    private bool cilindro;            // superfície curva (tronco), completa ou só um arco
    private float perimetro;          // cilindro: comprimento da volta (para o "wrap" do u)
    private float raioReferencia;     // cilindro: para converter ângulo em u
    private Vector3[] pontos;         // posição local sem deformação
    private Vector3[] paraDentro;     // direção local que entra na superfície
    private Vector2[] uv;             // coordenadas da superfície de cada ponto
    private float[] alturaFora;       // quanto cada ponto está "para fora" (z do paredão / raio do tronco)
    private int[] tris;               // trios de índices (já na ordem certa)
    private int[] subTri;             // submalha base de cada triângulo
    private int submalhasBase;

    private readonly Dictionary<object, Buraco> buracos = new Dictionary<object, Buraco>();
    private bool sujo = true;

    private Mesh malha;
    private readonly List<Vector3> verts = new List<Vector3>();
    private List<int>[] listas;
    private float[] desloc, fundo, labio;
    // corte em arco
    private int[][] vizinhos;          // vértices ligados por aresta (montado uma vez)
    private bool[] dentroCorte, puxado;
    private Vector3[] posCorte;
    private Vector2[] uvCorte;

    public int SubmalhaInterior => submalhasBase;
    public int SubmalhaBorda => submalhasBase + 1;

    // ------------------------------------------------------------------ buracos

    public void DefinirBuraco(object chave, Buraco b)
    {
        buracos[chave] = b;
        sujo = true;
    }

    public void RemoverBuraco(object chave)
    {
        if (buracos.Remove(chave)) sujo = true;
    }

    /// <summary>Espaçamento aproximado da malha fina (mundo). Uma aresta pode "pendurar" até essa distância
    /// além da borda da deformação, então quem esconde a borda precisa cobrir essa sobra.</summary>
    public float Celula
    {
        get
        {
            if (pontos == null || nu < 2 || nv < 2) return 0f;
            int meio = (nv / 2) * nu + nu / 2;
            float du = Vector3.Distance(pontos[meio], pontos[Mathf.Min(meio + 1, pontos.Length - 1)]);
            float dv = Vector3.Distance(pontos[meio], pontos[Mathf.Min(meio + nu, pontos.Length - 1)]);
            return Mathf.Max(du, dv) * transform.lossyScale.x;
        }
    }

    /// <summary>Quanto um ponto do mundo está "para fora": z local no paredão, distância do eixo no tronco.</summary>
    public float AlturaFora(Vector3 pontoMundo)
    {
        var l = transform.InverseTransformPoint(pontoMundo);
        return cilindro ? new Vector2(l.x, l.z).magnitude : l.z;
    }

    /// <summary>Direção (mundo) que sai da superfície naquele ponto: frente do paredão ou raio do tronco.</summary>
    public Vector3 DirecaoFora(Vector3 pontoMundo)
    {
        if (!cilindro) return transform.forward;
        var d = pontoMundo - transform.position;
        d.y = 0f;
        return d.sqrMagnitude < 1e-6f ? transform.forward : d.normalized;
    }

    /// <summary>Ponto do mundo → coordenadas (u, v) da superfície.</summary>
    public Vector2 ParaSuperficie(Vector3 pontoMundo)
    {
        var l = transform.InverseTransformPoint(pontoMundo);
        if (!cilindro) return new Vector2(l.x, l.y);
        float ang = Mathf.Atan2(l.z, l.x);
        if (ang < 0f) ang += Mathf.PI * 2f;
        return new Vector2(ang * raioReferencia, l.y);
    }

    private void LateUpdate()
    {
        if (sujo) Reconstruir();
    }

    // ------------------------------------------------------------------ deformação

    public void Reconstruir()
    {
        sujo = false;
        int n = pontos.Length;
        if (desloc == null || desloc.Length != n) { desloc = new float[n]; fundo = new float[n]; labio = new float[n]; }
        if (alturaFora == null || alturaFora.Length != n)
        {
            alturaFora = new float[n];
            for (int k = 0; k < n; k++)
                alturaFora[k] = cilindro ? new Vector2(pontos[k].x, pontos[k].z).magnitude : pontos[k].z;
        }

        bool temCorte = false;
        for (int k = 0; k < n; k++)
        {
            float d = 0f, f = 0f, l = 0f;
            foreach (var b in buracos.Values)
            {
                if (b.corteArco) { temCorte = true; continue; }
                float du = uv[k].x - b.centro.x;
                if (fechadaEmU) du = Mathf.Repeat(du + perimetro * 0.5f, perimetro) - perimetro * 0.5f;
                float x = Mathf.Abs(du / b.rx), y = Mathf.Abs((uv[k].y - b.centro.y) / b.ry);
                // "superelipse": boca de cantos arredondados, entre círculo e retângulo
                float e = Mathf.Pow(x * x * x + y * y * y, 1f / 3f);

                float q0 = b.fimQueda > b.inicioQueda ? b.inicioQueda : 0.78f;
                float q1 = b.fimQueda > b.inicioQueda ? b.fimQueda : 1f;
                if (e < q1)
                {
                    // fundo chato e paredes íngremes perto da boca = nicho onde o bicho cabe
                    float t = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(q0, q1, e));
                    float di = b.profundidade * t;
                    if (di > d) { d = di; f = t; }
                }
                if (b.raioAplanar > 0f && e < b.raioAplanar)
                {
                    float excesso = alturaFora[k] - b.limiteFora;
                    if (excesso > d) d = excesso; // empurra para trás o relevo que furaria a moldura
                }
                if (e >= q1 && b.borda > 0f && e < q1 + 0.35f)
                {
                    float li = b.borda * Mathf.Sin(Mathf.PI * (e - q1) / 0.35f);
                    if (li > l) l = li;
                }
            }
            desloc[k] = d > 0f ? d : -l;   // negativo = lábio saindo da superfície
            fundo[k] = f;
            labio[k] = d > 0f ? 0f : (l > 0f ? 1f : 0f);
        }

        if (temCorte) PrepararCorte(n);

        verts.Clear();
        foreach (var lista in listas) lista.Clear();

        for (int t = 0; t < subTri.Length; t++)
        {
            int a = tris[t * 3], b = tris[t * 3 + 1], c = tris[t * 3 + 2];
            if (temCorte && (dentroCorte[a] || dentroCorte[b] || dentroCorte[c]))
            {
                // tem vértice dentro que não foi para a beirada → triângulo some
                if ((dentroCorte[a] && !puxado[a]) || (dentroCorte[b] && !puxado[b]) || (dentroCorte[c] && !puxado[c]))
                    continue;
                // todos na beirada → está dentro da boca
                if (dentroCorte[a] && dentroCorte[b] && dentroCorte[c] &&
                    DentroDeAlgumCorte((uvCorte[a] + uvCorte[b] + uvCorte[c]) / 3f, 0.999f))
                    continue;
                int j0 = verts.Count;
                verts.Add(posCorte[a]); verts.Add(posCorte[b]); verts.Add(posCorte[c]);
                listas[subTri[t]].Add(j0); listas[subTri[t]].Add(j0 + 1); listas[subTri[t]].Add(j0 + 2);
                continue;
            }
            float mf = (fundo[a] + fundo[b] + fundo[c]) / 3f;
            float ml = (labio[a] + labio[b] + labio[c]) / 3f;
            int sub = mf > 0.3f ? SubmalhaInterior : ml > 0.5f ? SubmalhaBorda : subTri[t];

            int i = verts.Count;
            verts.Add(pontos[a] + paraDentro[a] * desloc[a]);
            verts.Add(pontos[b] + paraDentro[b] * desloc[b]);
            verts.Add(pontos[c] + paraDentro[c] * desloc[c]);
            listas[sub].Add(i); listas[sub].Add(i + 1); listas[sub].Add(i + 2);
        }

        malha.Clear();
        malha.indexFormat = verts.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
        malha.SetVertices(verts);
        malha.subMeshCount = listas.Length;
        for (int s = 0; s < listas.Length; s++) malha.SetTriangles(listas[s], s, false);
        malha.RecalculateNormals();
        malha.RecalculateBounds();
    }

    // ------------------------------------------------------------------ corte em arco

    private bool DentroDeAlgumCorte(Vector2 p, float encolhe = 1f)
    {
        foreach (var b in buracos.Values)
        {
            if (!b.corteArco) continue;
            float du = p.x - b.centro.x;
            if (fechadaEmU) du = Mathf.Repeat(du + perimetro * 0.5f, perimetro) - perimetro * 0.5f;
            float dv = p.y - b.centro.y;
            if (dv <= 0f) continue;
            float x = du / b.rx, y = dv / b.ry;
            if (x * x + y * y < encolhe * encolhe) return true;
        }
        return false;
    }

    private void PrepararCorte(int n)
    {
        if (vizinhos == null)
        {
            var conj = new HashSet<int>[n];
            for (int k = 0; k < n; k++) conj[k] = new HashSet<int>();
            for (int t = 0; t < tris.Length; t += 3)
                for (int e = 0; e < 3; e++)
                {
                    int p = tris[t + e], q = tris[t + (e + 1) % 3];
                    conj[p].Add(q); conj[q].Add(p);
                }
            vizinhos = new int[n][];
            for (int k = 0; k < n; k++) { vizinhos[k] = new int[conj[k].Count]; conj[k].CopyTo(vizinhos[k]); }
        }
        if (dentroCorte == null || dentroCorte.Length != n)
        {
            dentroCorte = new bool[n]; puxado = new bool[n]; posCorte = new Vector3[n]; uvCorte = new Vector2[n];
        }

        for (int k = 0; k < n; k++)
        {
            dentroCorte[k] = DentroDeAlgumCorte(uv[k]);
            puxado[k] = false;
            posCorte[k] = pontos[k] + paraDentro[k] * desloc[k];
            uvCorte[k] = uv[k];
        }

        // Cada vértice de dentro que encosta num de fora desliza pela aresta até a linha do arco
        // (a aresta está na superfície, então o ponto novo também está). Escolhe a menor distância.
        for (int k = 0; k < n; k++)
        {
            if (!dentroCorte[k]) continue;
            float melhor = float.MaxValue;
            foreach (int w in vizinhos[k])
            {
                if (dentroCorte[w]) continue;
                float lo = 0f, hi = 1f;      // lo = dentro, hi = fora
                for (int it = 0; it < 14; it++)
                {
                    float m = (lo + hi) * 0.5f;
                    if (DentroDeAlgumCorte(Vector2.Lerp(uv[k], uv[w], m))) lo = m; else hi = m;
                }
                var pw = pontos[w] + paraDentro[w] * desloc[w];
                var p0 = pontos[k] + paraDentro[k] * desloc[k];
                float dist = hi * (pw - p0).sqrMagnitude;
                if (dist < melhor)
                {
                    melhor = dist;
                    posCorte[k] = Vector3.Lerp(p0, pw, hi);
                    uvCorte[k] = Vector2.Lerp(uv[k], uv[w], hi);
                    puxado[k] = true;
                }
            }
        }
    }

    // ------------------------------------------------------------------ montagem comum

    private void Preparar(Material[] materiais, int quantasBase)
    {
        submalhasBase = quantasBase;
        listas = new List<int>[quantasBase + 2];
        for (int i = 0; i < listas.Length; i++) listas[i] = new List<int>();

        malha = new Mesh { name = "SuperficieDeformavel" };
        malha.MarkDynamic();
        GetComponent<MeshFilter>().sharedMesh = malha;
        GetComponent<MeshRenderer>().sharedMaterials = materiais;
    }

    /// <summary>Colisor com a superfície sem deformação (vértices compartilhados, mais leve).</summary>
    private void CriarColisor()
    {
        var m = new Mesh { name = "SuperficieColisor" };
        if (pontos.Length > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        m.SetVertices(pontos);
        m.SetTriangles(tris, 0);
        m.RecalculateBounds();
        var col = gameObject.AddComponent<MeshCollider>();
        col.sharedMesh = m;
    }

    private void AdicionarTri(List<int> lista, List<int> subs, int a, int b, int c, Vector3 normalDesejada, int sub)
    {
        var n = Vector3.Cross(pontos[b] - pontos[a], pontos[c] - pontos[a]);
        if (Vector3.Dot(n, normalDesejada) < 0f) { var x = b; b = c; c = x; }
        lista.Add(a); lista.Add(b); lista.Add(c);
        subs.Add(sub);
    }

    // ------------------------------------------------------------------ paredão

    /// <summary>
    /// Paredão no plano XY (frente para +Z), pivô no centro da base.
    /// materiais = cores das camadas (quantasCamadas) + interior + borda.
    /// </summary>
    public static SuperficieDeformavel CriarParede(GameObject go, float largura, float altura,
        int colunasGrossas, int subdivisao, float relevo, int quantasCamadas, int semente, Material[] materiais)
    {
        var s = go.AddComponent<SuperficieDeformavel>();
        s.Preparar(materiais, quantasCamadas);

        int cg = Mathf.Max(2, colunasGrossas);
        int lg = Mathf.Max(2, Mathf.RoundToInt(cg * altura / largura));
        float cw = largura / cg, ch = altura / lg;
        float alturaCamada = altura / quantasCamadas;

        // --- grade grossa: alturas do relevo
        var rnd = new System.Random(semente);
        float ox = (float)rnd.NextDouble() * 100f, oy = (float)rnd.NextDouble() * 100f;
        var z = new float[cg + 1, lg + 1];
        for (int y = 0; y <= lg; y++)
            for (int x = 0; x <= cg; x++)
            {
                float px = -largura / 2f + x * cw, py = y * ch;
                float r = MalhaLowPoly.Ruido(px * 0.12f + ox, py * 0.12f + oy) - 0.5f;
                float camada = Mathf.Repeat(py / alturaCamada, 1f);
                z[x, y] = (r * 1.6f + (camada < 0.25f ? 0.35f : 0f)) * relevo;
            }

        // camada (cor) de cada triângulo grosso, pela altura do centro + um pouco de ruído
        int CamadaGrossa(int x, int y, bool metadeA)
        {
            float cx = -largura / 2f + (x + (metadeA ? 0.33f : 0.67f)) * cw;
            float cy = (y + (metadeA ? 0.67f : 0.33f)) * ch;
            float desl = (MalhaLowPoly.Ruido(cx * 0.08f + oy, cy * 0.05f + ox, 2) - 0.5f) * alturaCamada * 0.7f;
            return Mathf.FloorToInt(Mathf.Repeat((cy + desl) / alturaCamada, quantasCamadas));
        }

        // relevo interpolado no triângulo grosso que contém (fx, fy) — mantém as facetas grandes
        float Z(int x, int y, float fx, float fy, out bool metadeA)
        {
            float za = z[x, y], zb = z[x + 1, y], zd = z[x, y + 1], ze = z[x + 1, y + 1];
            if (((x + y) & 1) == 0)
            {   // diagonal a–e
                metadeA = fy >= fx;
                return metadeA ? za + fy * (zd - za) + fx * (ze - zd) : za + fx * (zb - za) + fy * (ze - zb);
            }
            // diagonal b–d
            metadeA = fx + fy <= 1f;
            return metadeA ? za + fx * (zb - za) + fy * (zd - za) : ze + (1f - fx) * (zd - ze) + (1f - fy) * (zb - ze);
        }

        // --- grade fina
        int k = Mathf.Max(1, subdivisao);
        s.nu = cg * k + 1;
        s.nv = lg * k + 1;
        int total = s.nu * s.nv;
        s.pontos = new Vector3[total];
        s.paraDentro = new Vector3[total];
        s.uv = new Vector2[total];

        for (int j = 0; j < s.nv; j++)
            for (int i = 0; i < s.nu; i++)
            {
                int x = Mathf.Min(i / k, cg - 1), y = Mathf.Min(j / k, lg - 1);
                float fx = (i - x * k) / (float)k, fy = (j - y * k) / (float)k;
                float px = -largura / 2f + i * cw / k, py = j * ch / k;
                int idx = j * s.nu + i;
                s.pontos[idx] = new Vector3(px, py, Z(x, y, fx, fy, out _));
                s.paraDentro[idx] = Vector3.back;
                s.uv[idx] = new Vector2(px, py);
            }

        var lista = new List<int>();
        var subs = new List<int>();
        for (int j = 0; j < s.nv - 1; j++)
            for (int i = 0; i < s.nu - 1; i++)
            {
                int x = Mathf.Min(i / k, cg - 1), y = Mathf.Min(j / k, lg - 1);
                int a = j * s.nu + i, b = a + 1, d = a + s.nu, e = d + 1;
                // mesma diagonal da célula grossa: nenhum triângulo fino atravessa um grosso
                if (((x + y) & 1) == 0)
                {
                    Z(x, y, (i - x * k + 0.25f) / k, (j - y * k + 0.75f) / k, out bool m1);
                    s.AdicionarTri(lista, subs, a, d, e, Vector3.forward, CamadaGrossa(x, y, m1));
                    Z(x, y, (i - x * k + 0.75f) / k, (j - y * k + 0.25f) / k, out bool m2);
                    s.AdicionarTri(lista, subs, a, e, b, Vector3.forward, CamadaGrossa(x, y, m2));
                }
                else
                {
                    Z(x, y, (i - x * k + 0.25f) / k, (j - y * k + 0.25f) / k, out bool m1);
                    s.AdicionarTri(lista, subs, a, d, b, Vector3.forward, CamadaGrossa(x, y, m1));
                    Z(x, y, (i - x * k + 0.75f) / k, (j - y * k + 0.75f) / k, out bool m2);
                    s.AdicionarTri(lista, subs, b, d, e, Vector3.forward, CamadaGrossa(x, y, m2));
                }
            }

        s.tris = lista.ToArray();
        s.subTri = subs.ToArray();
        s.CriarColisor();
        s.Reconstruir();
        return s;
    }

    // ------------------------------------------------------------------ tronco

    /// <summary>
    /// Tronco cilíndrico vertical, pivô no centro da base.
    /// materiais = 2 tons de casca + interior + borda (anel claro em volta dos buracos).
    /// </summary>
    /// <param name="arcoGraus">
    /// 360 = tronco inteiro. Menos que isso = só a parte da frente (arco centrado no -X local),
    /// para troncos enormes onde a câmera só vê um pedaço — economiza muitos vértices.
    /// </param>
    public static SuperficieDeformavel CriarTronco(GameObject go, float raio, float altura,
        int ladosGrossos, int aneisGrossos, int subdivU, int subdivV, int semente, Material[] materiais,
        float arcoGraus = 360f, float sulcoAbs = -1f, float tremorAbs = -1f)
    {
        var s = go.AddComponent<SuperficieDeformavel>();
        s.Preparar(materiais, 2);
        bool fechado = arcoGraus >= 359.9f;
        s.cilindro = true;
        s.fechadaEmU = fechado;
        s.raioReferencia = raio;
        s.perimetro = Mathf.PI * 2f * raio;
        float arco = fechado ? Mathf.PI * 2f : arcoGraus * Mathf.Deg2Rad;
        float a0 = fechado ? 0f : Mathf.PI - arco * 0.5f; // o arco fica longe do "corte" do Atan2 (ângulo 0)
        int colunasGrossas = fechado ? ladosGrossos : ladosGrossos + 1;

        // --- grade grossa: posições com sulcos alternados e base alargada (raízes)
        var rnd = new System.Random(semente);
        var g = new Vector3[colunasGrossas, aneisGrossos + 1];
        for (int y = 0; y <= aneisGrossos; y++)
        {
            float t = (float)y / aneisGrossos;
            float alarga = 1f + 0.22f * Mathf.Pow(Mathf.Max(0f, 1f - t / 0.18f), 2f);
            for (int i = 0; i < colunasGrossas; i++)
            {
                float a = a0 + i * arco / ladosGrossos;
                // sulco alternado e tremor: relativos ao raio, ou em unidades do mundo se informados
                // (num tronco gigante, 6% do raio vira um degrau enorme)
                float sulco = (i % 2 == 0) ? 0f : (sulcoAbs >= 0f ? sulcoAbs : raio * 0.06f);
                float tremor = ((float)rnd.NextDouble() - 0.5f) * (tremorAbs >= 0f ? tremorAbs * 2f : raio * 0.05f);
                float r = raio * alarga - sulco + tremor;
                g[i, y] = new Vector3(Mathf.Cos(a) * r, altura * t, Mathf.Sin(a) * r);
            }
        }

        // ponto interpolado no triângulo grosso (diagonal a–e fixa)
        Vector3 P(int x, int y, float fx, float fy)
        {
            int x1 = fechado ? (x + 1) % ladosGrossos : x + 1;
            Vector3 a = g[x, y], b = g[x1, y], d = g[x, y + 1], e = g[x1, y + 1];
            return fy >= fx ? a + fy * (d - a) + fx * (e - d) : a + fx * (b - a) + fy * (e - b);
        }

        int ku = Mathf.Max(1, subdivU), kv = Mathf.Max(1, subdivV);
        s.nu = ladosGrossos * ku + (fechado ? 0 : 1);      // fechado: sem coluna repetida
        s.nv = aneisGrossos * kv + 1;
        int total = s.nu * s.nv;
        s.pontos = new Vector3[total];
        s.paraDentro = new Vector3[total];
        s.uv = new Vector2[total];

        for (int jv = 0; jv < s.nv; jv++)
            for (int iu = 0; iu < s.nu; iu++)
            {
                int x = Mathf.Min(iu / ku, ladosGrossos - 1), y = Mathf.Min(jv / kv, aneisGrossos - 1);
                float fx = (iu - x * ku) / (float)ku, fy = (jv - y * kv) / (float)kv;
                var p = P(x, y, fx, fy);
                int idx = jv * s.nu + iu;
                s.pontos[idx] = p;
                var radial = new Vector3(p.x, 0f, p.z);
                s.paraDentro[idx] = radial.sqrMagnitude > 1e-6f ? -radial.normalized : Vector3.zero;
                s.uv[idx] = new Vector2((a0 + iu * arco / (ladosGrossos * ku)) * raio, p.y);
            }

        var lista = new List<int>();
        var subs = new List<int>();
        for (int jv = 0; jv < s.nv - 1; jv++)
            for (int iu = 0; iu < (fechado ? s.nu : s.nu - 1); iu++)
            {
                int iu1 = (iu + 1) % s.nu;
                int a = jv * s.nu + iu, b = jv * s.nu + iu1, d = a + s.nu, e = b + s.nu;
                int cor = (iu / ku) % 2;
                var meio = (s.pontos[a] + s.pontos[e]) * 0.5f;
                var fora = new Vector3(meio.x, 0f, meio.z);
                s.AdicionarTri(lista, subs, a, d, e, fora, cor);
                s.AdicionarTri(lista, subs, a, e, b, fora, cor);
            }

        s.tris = lista.ToArray();
        s.subTri = subs.ToArray();
        s.CriarColisor();
        s.Reconstruir();
        return s;
    }
}
