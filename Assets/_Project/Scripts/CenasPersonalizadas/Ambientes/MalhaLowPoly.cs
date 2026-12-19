using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Gera malhas low poly (faces chapadas, sem textura) por código.
/// Todas usam "flat shading": cada triângulo tem seus próprios vértices, o que dá o visual facetado.
/// As malhas "unitárias" (prisma, rocha, toro) ficam em cache e são reaproveitadas com escala.
/// </summary>
public static class MalhaLowPoly
{
    // ------------------------------------------------------------------ construtor genérico

    public class Construtor
    {
        private readonly List<Vector3> vertices = new List<Vector3>();
        private readonly List<List<int>> submalhas = new List<List<int>>();

        public Construtor(int quantidadeSubmalhas = 1)
        {
            for (int i = 0; i < Mathf.Max(1, quantidadeSubmalhas); i++) submalhas.Add(new List<int>());
        }

        /// <summary>Triângulo virado para o lado de "normalDesejada" (corrige a ordem sozinho).</summary>
        public void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 normalDesejada, int submalha = 0)
        {
            // Na Unity, a face da frente tem normal = cross(b - a, c - a).
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), normalDesejada) < 0f) { var t = b; b = c; c = t; }
            int i = vertices.Count;
            vertices.Add(a); vertices.Add(b); vertices.Add(c);
            var lista = submalhas[Mathf.Clamp(submalha, 0, submalhas.Count - 1)];
            lista.Add(i); lista.Add(i + 1); lista.Add(i + 2);
        }

        /// <summary>Triângulo virado para fora, em relação a um ponto interno.</summary>
        public void TriFora(Vector3 a, Vector3 b, Vector3 c, Vector3 pontoInterno, int submalha = 0)
        {
            Vector3 centro = (a + b + c) / 3f;
            Tri(a, b, c, centro - pontoInterno, submalha);
        }

        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normalDesejada, int submalha = 0)
        {
            Tri(a, b, c, normalDesejada, submalha);
            Tri(a, c, d, normalDesejada, submalha);
        }

        public Mesh Gerar(string nome)
        {
            var m = new Mesh { name = nome };
            if (vertices.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.SetVertices(vertices);
            m.subMeshCount = submalhas.Count;
            for (int i = 0; i < submalhas.Count; i++) m.SetTriangles(submalhas[i], i);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }
    }

    // ------------------------------------------------------------------ cache

    private static readonly Dictionary<string, Mesh> cache = new Dictionary<string, Mesh>();

    private static Mesh DoCache(string chave, System.Func<Mesh> gerar)
    {
        if (cache.TryGetValue(chave, out var m) && m != null) return m;
        m = gerar();
        cache[chave] = m;
        return m;
    }

    // ------------------------------------------------------------------ formas unitárias

    /// <summary>
    /// Prisma/cone de "lados" faces, pivô no centro da base, altura 1 no eixo Y.
    /// raioTopo = 0 vira um cone. "irregular" (0–0.3) entorta os raios para parecer natural.
    /// </summary>
    public static Mesh Prisma(int lados, float raioBase, float raioTopo, float irregular = 0f, int semente = 0)
    {
        string chave = $"prisma_{lados}_{raioBase}_{raioTopo}_{irregular}_{semente}";
        return DoCache(chave, () =>
        {
            var rnd = new System.Random(semente);
            var c = new Construtor();
            var baixo = new Vector3[lados];
            var cima = new Vector3[lados];
            for (int i = 0; i < lados; i++)
            {
                float a = i * Mathf.PI * 2f / lados;
                float j1 = 1f + ((float)rnd.NextDouble() * 2f - 1f) * irregular;
                float j2 = 1f + ((float)rnd.NextDouble() * 2f - 1f) * irregular;
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                baixo[i] = dir * raioBase * j1;
                cima[i] = dir * raioTopo * j2 + Vector3.up;
            }

            var meio = new Vector3(0f, 0.5f, 0f);
            for (int i = 0; i < lados; i++)
            {
                int n = (i + 1) % lados;
                if (raioTopo > 0f) c.TriFora(baixo[i], cima[i], cima[n], meio);
                c.TriFora(baixo[i], cima[n], baixo[n], meio);
                if (raioTopo > 0f) c.Tri(Vector3.up, cima[i], cima[n], Vector3.up);
                c.Tri(Vector3.zero, baixo[i], baixo[n], Vector3.down);
            }
            return c.Gerar(chave);
        });
    }

    /// <summary>Pedra/arbusto: icosaedro com os vértices empurrados aleatoriamente. Pivô no centro, raio ~1.</summary>
    public static Mesh Rocha(int semente, float irregular = 0.25f)
    {
        string chave = $"rocha_{semente}_{irregular}";
        return DoCache(chave, () =>
        {
            var rnd = new System.Random(semente);
            float t = (1f + Mathf.Sqrt(5f)) / 2f;
            var v = new List<Vector3>
            {
                new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0),
                new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t),
                new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1),
            };
            int[] f =
            {
                0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
                3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1
            };
            for (int i = 0; i < v.Count; i++)
                v[i] = v[i].normalized * (1f + ((float)rnd.NextDouble() * 2f - 1f) * irregular);

            var c = new Construtor();
            for (int i = 0; i < f.Length; i += 3)
                c.TriFora(v[f[i]], v[f[i + 1]], v[f[i + 2]], Vector3.zero);
            return c.Gerar(chave);
        });
    }

    /// <summary>Anel (toro) deitado no plano XZ, raio 1, eixo Y. "grossura" é o raio do tubo.</summary>
    public static Mesh Toro(int segmentos, int ladosTubo, float grossura)
    {
        string chave = $"toro_{segmentos}_{ladosTubo}_{grossura}";
        return DoCache(chave, () =>
        {
            var c = new Construtor();
            Vector3 Ponto(int s, int l)
            {
                float a = s * Mathf.PI * 2f / segmentos;
                float b = l * Mathf.PI * 2f / ladosTubo;
                var centro = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                return centro * (1f + grossura * Mathf.Cos(b)) + Vector3.up * grossura * Mathf.Sin(b);
            }
            Vector3 CentroTubo(int s, float meioS)
            {
                float a = (s + meioS) * Mathf.PI * 2f / segmentos;
                return new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            }
            for (int s = 0; s < segmentos; s++)
                for (int l = 0; l < ladosTubo; l++)
                {
                    Vector3 p00 = Ponto(s, l), p10 = Ponto(s + 1, l), p11 = Ponto(s + 1, l + 1), p01 = Ponto(s, l + 1);
                    Vector3 meio = (p00 + p10 + p11 + p01) / 4f;
                    c.Quad(p00, p10, p11, p01, meio - CentroTubo(s, 0.5f));
                }
            return c.Gerar(chave);
        });
    }

    // ------------------------------------------------------------------ moldura de toca

    /// <summary>
    /// Toca pronta: moldura (aro na frente), paredes do túnel e fundo. Espaço local: X direita, Y cima,
    /// Z para fora da superfície; origem no centro da boca. Formato de superelipse (cantos arredondados).
    /// Submalhas: 0 = moldura, 1 = paredes internas, 2 = fundo.
    /// </summary>
    public static Mesh Moldura(float rxTubo, float ryTubo, float rxFora, float ryFora, float profundidade,
                               float saliencia, float cobertura, float irregular, int semente, int segmentos = 32)
    {
        var rnd = new System.Random(semente);
        var unit = new Vector2[segmentos];
        var jit = new float[segmentos];
        for (int i = 0; i < segmentos; i++)
        {
            float a = i * Mathf.PI * 2f / segmentos;
            float c = Mathf.Cos(a), s = Mathf.Sin(a);
            unit[i] = new Vector2(Mathf.Sign(c) * Mathf.Pow(Mathf.Abs(c), 2f / 3f), Mathf.Sign(s) * Mathf.Pow(Mathf.Abs(s), 2f / 3f));
            jit[i] = 1f + ((float)rnd.NextDouble() * 2f - 1f) * irregular;
        }

        Vector3 Tubo(int i, float z) => new Vector3(unit[i].x * rxTubo, unit[i].y * ryTubo, z);
        Vector3 Fora(int i, float z) => new Vector3(unit[i].x * rxFora * jit[i], unit[i].y * ryFora * jit[i], z);

        var c3 = new Construtor(3);
        float zf = saliencia, zt = -cobertura, zb = -profundidade;
        for (int i = 0; i < segmentos; i++)
        {
            int n = (i + 1) % segmentos;
            var meio = (unit[i] + unit[n]) * 0.5f;
            var radial = new Vector3(meio.x, meio.y, 0f);

            // frente do aro
            c3.Quad(Tubo(i, zf), Fora(i, zf), Fora(n, zf), Tubo(n, zf), Vector3.forward, 0);
            // lado de fora do aro, entrando na superfície (cobre relevo e curvatura)
            c3.Quad(Fora(i, zf), Fora(i, zt), Fora(n, zt), Fora(n, zf), radial, 0);
            // paredes do túnel (viradas para dentro)
            c3.Quad(Tubo(i, zf), Tubo(n, zf), Tubo(n, zb), Tubo(i, zb), -radial, 1);
            // fundo
            c3.Tri(new Vector3(0f, 0f, zb), Tubo(i, zb), Tubo(n, zb), Vector3.forward, 2);
        }
        return c3.Gerar("Moldura");
    }

    /// <summary>
    /// Toca em ARCO (Tronco): a moldura é o próprio buraco. Boca em meio círculo com chão reto na altura
    /// do pé do bicho, cavidade em cúpula (quarto de elipsoide) indo para dentro, e aro em volta que
    /// acompanha a superfície de fora (via "superficieZ"), afundando nela na borda externa.
    /// Espaço local: X lado, Y cima, Z para fora; origem no meio do chão, na boca.
    /// "minimoFora(direção a partir de (0, centroY))": distância mínima que o aro precisa cobrir
    /// (onde a deformação da malha volta à superfície).
    /// Submalhas: 0 = aro, 1 = paredes e chão, 2 = fundo escuro.
    /// </summary>
    public static Mesh Arco(float rx, float ry, float profundidade, float saliencia, float larguraAro,
                            float centroY, System.Func<Vector2, float> minimoFora,
                            System.Func<float, float, float> superficieZ,
                            float irregular, int semente, int segArco = 36, int segChao = 10,
                            int aneisAro = 4, int meridianos = 7)
    {
        var rnd = new System.Random(semente);

        // --- contorno da boca: arco (direita → esquerda) e chão (esquerda → direita)
        var dentro = new List<Vector2>();
        for (int i = 0; i <= segArco; i++)
        {
            float a = Mathf.PI * i / segArco;
            dentro.Add(new Vector2(Mathf.Cos(a) * rx, Mathf.Sin(a) * ry));
        }
        for (int i = 1; i < segChao; i++) dentro.Add(new Vector2(-rx + 2f * rx * i / segChao, 0f));
        int n = dentro.Count;

        // --- contorno externo: na mesma direção (a partir de um centro), suavizado
        var c = new Vector2(0f, centroY);
        var dir = new Vector2[n];
        var distDentro = new float[n];
        var distFora = new float[n];
        var minimo = new float[n];
        for (int i = 0; i < n; i++)
        {
            var d = dentro[i] - c;
            distDentro[i] = d.magnitude;
            dir[i] = d / Mathf.Max(1e-5f, distDentro[i]);
            minimo[i] = Mathf.Max(distDentro[i] + larguraAro * 0.55f, minimoFora(dir[i]));
            distFora[i] = Mathf.Max(distDentro[i] + larguraAro, minimo[i] + larguraAro * 0.15f)
                          * (1f + ((float)rnd.NextDouble() * 2f - 1f) * irregular);
        }
        var tmp = new float[n];
        for (int passo = 0; passo < 4; passo++)
        {
            for (int i = 0; i < n; i++)
                tmp[i] = (distFora[(i + n - 1) % n] + 2f * distFora[i] + distFora[(i + 1) % n]) * 0.25f;
            for (int i = 0; i < n; i++) distFora[i] = Mathf.Max(tmp[i], minimo[i]);
        }

        // --- aro: anéis do contorno interno ao externo, colados na superfície
        int K = Mathf.Max(2, aneisAro);
        var aro = new Vector3[n, K + 1];
        float afunda = saliencia * 0.5f + larguraAro * 0.06f;
        for (int i = 0; i < n; i++)
            for (int k = 0; k <= K; k++)
            {
                float t = k / (float)K;
                var p = c + dir[i] * Mathf.Lerp(distDentro[i], distFora[i], t);
                float perfil = t < 0.3f ? 1f : 1f - Mathf.SmoothStep(0f, 1f, (t - 0.3f) / 0.7f);
                float z = superficieZ(p.x, p.y) + saliencia * perfil - afunda * Mathf.SmoothStep(0f, 1f, (t - 0.6f) / 0.4f);
                aro[i, k] = new Vector3(p.x, p.y, z);
            }

        var b = new Construtor(3);
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            for (int k = 0; k < K; k++)
                b.Quad(aro[i, k], aro[j, k], aro[j, k + 1], aro[i, k + 1], Vector3.forward, 0);
        }

        // --- cavidade: de cada ponto da boca até o fundo (0, 0, -profundidade)
        var centroCavidade = new Vector3(0f, ry * 0.3f, -profundidade * 0.4f);
        var cav = new Vector3[n, meridianos + 1];
        for (int i = 0; i < n; i++)
        {
            float z0 = aro[i, 0].z;
            for (int m = 0; m <= meridianos; m++)
            {
                float f = Mathf.PI * 0.5f * m / meridianos;
                float co = Mathf.Cos(f), si = Mathf.Sin(f);
                cav[i, m] = new Vector3(dentro[i].x * co, dentro[i].y * co, z0 * (1f - si) - profundidade * si);
            }
        }
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            bool chao = dentro[i].y < 1e-4f && dentro[j].y < 1e-4f;
            for (int m = 0; m < meridianos; m++)
            {
                int sub = chao || m < meridianos / 2 ? 1 : 2;
                Vector3 a0 = cav[i, m], a1 = cav[j, m], b1 = cav[j, m + 1], b0 = cav[i, m + 1];
                Vector3 meio = (a0 + a1 + b0 + b1) * 0.25f;
                Vector3 normal = chao ? Vector3.up : centroCavidade - meio;
                if ((a0 - a1).sqrMagnitude > 1e-10f) b.Tri(a0, a1, b1, normal, sub);
                if ((b0 - b1).sqrMagnitude > 1e-10f) b.Tri(a0, b1, b0, normal, sub);
            }
        }
        return b.Gerar("TocaArco");
    }


    // ------------------------------------------------------------------ formas grandes (não ficam em cache)

    /// <summary>Ruído em camadas (0..1).</summary>
    public static float Ruido(float x, float y, int oitavas = 3)
    {
        float soma = 0f, amp = 1f, freq = 1f, total = 0f;
        for (int i = 0; i < oitavas; i++)
        {
            soma += Mathf.PerlinNoise(x * freq + 17.3f * i, y * freq + 31.7f * i) * amp;
            total += amp;
            amp *= 0.5f;
            freq *= 2f;
        }
        return soma / total;
    }

    /// <summary>
    /// Paredão no plano XY, de frente para +Z, com relevo em Z.
    /// As faixas de cor (submalhas) seguem a altura, como camadas de rocha.
    /// </summary>
    public static Mesh Parede(float largura, float altura, int colunas, float relevo, int faixas, int semente)
    {
        int linhas = Mathf.Max(2, Mathf.RoundToInt(colunas * altura / largura));
        var rnd = new System.Random(semente);
        float ox = (float)rnd.NextDouble() * 100f, oy = (float)rnd.NextDouble() * 100f;
        float celX = largura / colunas, celY = altura / linhas;
        float alturaFaixa = altura / faixas;

        var p = new Vector3[colunas + 1, linhas + 1];
        for (int y = 0; y <= linhas; y++)
            for (int x = 0; x <= colunas; x++)
            {
                float px = -largura / 2f + x * celX;
                float py = y * celY;
                // Mexe um pouco os vértices internos para os triângulos não ficarem todos iguais
                if (x > 0 && x < colunas) px += ((float)rnd.NextDouble() - 0.5f) * celX * 0.6f;
                if (y > 0 && y < linhas) py += ((float)rnd.NextDouble() - 0.5f) * celY * 0.6f;

                // Relevo: ruído + degraus por camada (saliências horizontais como num cânion)
                float r = Ruido(px * 0.12f + ox, py * 0.12f + oy) - 0.5f;
                float camada = Mathf.Repeat(py / alturaFaixa, 1f);
                float degrau = camada < 0.25f ? 0.35f : 0f;
                p[x, y] = new Vector3(px, py, (r * 1.6f + degrau) * relevo);
            }

        var c = new Construtor(faixas);
        for (int y = 0; y < linhas; y++)
            for (int x = 0; x < colunas; x++)
            {
                Vector3 a = p[x, y], b = p[x + 1, y], d = p[x, y + 1], e = p[x + 1, y + 1];
                int Faixa(Vector3 q1, Vector3 q2, Vector3 q3)
                {
                    float cy = (q1.y + q2.y + q3.y) / 3f;
                    float desloc = (Ruido(q1.x * 0.08f + oy, cy * 0.05f + ox, 2) - 0.5f) * alturaFaixa * 0.7f;
                    return Mathf.FloorToInt(Mathf.Repeat((cy + desloc) / alturaFaixa, faixas));
                }
                // alterna a diagonal para o padrão não ficar repetitivo
                if (((x + y) & 1) == 0)
                {
                    c.Tri(a, d, e, Vector3.forward, Faixa(a, d, e));
                    c.Tri(a, e, b, Vector3.forward, Faixa(a, e, b));
                }
                else
                {
                    c.Tri(a, d, b, Vector3.forward, Faixa(a, d, b));
                    c.Tri(b, d, e, Vector3.forward, Faixa(b, d, e));
                }
            }
        return c.Gerar("Parede");
    }

    /// <summary>
    /// Tronco: cilindro vertical (pivô no centro da base) com sulcos de casca e base alargada (raízes).
    /// Submalha 0 e 1 = dois tons de casca alternados por coluna, como nos desenhos.
    /// </summary>
    public static Mesh Tronco(float raio, float altura, int lados, int aneis, int semente)
    {
        var rnd = new System.Random(semente);
        var p = new Vector3[lados, aneis + 1];
        for (int y = 0; y <= aneis; y++)
        {
            float h = altura * y / aneis;
            float t = (float)y / aneis;
            float alarga = 1f + 0.45f * Mathf.Pow(Mathf.Max(0f, 1f - t / 0.18f), 2f); // base mais larga
            for (int i = 0; i < lados; i++)
            {
                float a = i * Mathf.PI * 2f / lados;
                float sulco = (i % 2 == 0) ? 1f : 0.94f; // colunas alternadas para dentro = sulcos
                float j = 1f + ((float)rnd.NextDouble() - 0.5f) * 0.05f;
                float r = raio * alarga * sulco * j;
                p[i, y] = new Vector3(Mathf.Cos(a) * r, h, Mathf.Sin(a) * r);
            }
        }

        var c = new Construtor(2);
        for (int y = 0; y < aneis; y++)
            for (int i = 0; i < lados; i++)
            {
                int n = (i + 1) % lados;
                Vector3 a = p[i, y], b = p[n, y], d = p[i, y + 1], e = p[n, y + 1];
                Vector3 meio = (a + b + d + e) / 4f;
                var fora = new Vector3(meio.x, 0f, meio.z);
                c.Quad(a, d, e, b, fora, i % 2);
            }
        return c.Gerar("Tronco");
    }
}

/// <summary>Materiais de cor chapada (URP Lit), um por cor, reaproveitados.</summary>
public static class Paleta
{
    private static readonly Dictionary<Color, Material> cache = new Dictionary<Color, Material>();
    private static Shader shader;

    public static Color Hex(string hex)
    {
        ColorUtility.TryParseHtmlString(hex, out var c);
        return c;
    }

    public static Material Mat(string hex) => Mat(Hex(hex));

    public static Material Mat(Color cor)
    {
        if (cache.TryGetValue(cor, out var m) && m != null) return m;

        if (shader == null)
            shader = Shader.Find("Universal Render Pipeline/Lit")
                     ?? Shader.Find("Universal Render Pipeline/Simple Lit")
                     ?? Shader.Find("Standard");

        m = new Material(shader) { name = "LowPoly_" + ColorUtility.ToHtmlStringRGB(cor), enableInstancing = true };
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", cor);
        m.color = cor;
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.12f);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
        cache[cor] = m;
        return m;
    }

    public static Material[] Mats(params string[] hex)
    {
        var lista = new Material[hex.Length];
        for (int i = 0; i < hex.Length; i++) lista[i] = Mat(hex[i]);
        return lista;
    }
}

/// <summary>Raycasts no cenário que ignoram os modelos importados e seus suportes.</summary>
public static class FisicaCena
{
    public static bool RaycastCenario(Ray raio, float distancia, out RaycastHit melhor)
    {
        melhor = default;
        bool achou = false;
        foreach (var h in Physics.RaycastAll(raio, distancia, ~0, QueryTriggerInteraction.Ignore))
        {
            if (h.collider.GetComponentInParent<ModeloInstanciado>() != null) continue;
            if (!achou || h.distance < melhor.distance) { melhor = h; achou = true; }
        }
        return achou;
    }

    /// <summary>Altura do chão embaixo de "p" (procura até 200 unidades acima e abaixo).</summary>
    public static bool AlturaDoChao(Vector3 p, out float y)
    {
        y = p.y;
        if (!RaycastCenario(new Ray(p + Vector3.up * 0.05f, Vector3.down), 400f, out var hit)) return false;
        y = hit.point.y;
        return true;
    }
}
