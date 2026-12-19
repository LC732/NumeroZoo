using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using GLTFast;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>Um GLB carregado e pronto para ser clonado.</summary>
public sealed class ModeloGlb
{
    public string Caminho;
    /// <summary>Objeto-molde (inativo). Já normalizado: maior dimensão = 1 e pivô no centro da base.</summary>
    public GameObject Molde;
    public bool TemAnimacao;
    public string[] Animacoes = Array.Empty<string>();
    /// <summary>Caixa do modelo no espaço do molde (já normalizado).</summary>
    public Bounds Limites;

    // ---- custo de desenho de UMA cópia (para achar modelos pesados)
    public int Triangulos;
    public int Malhas;
    public int MalhasAnimadas;   // SkinnedMeshRenderer
    public int Ossos;
    public int Materiais;
    public int MaiorTextura;     // lado da maior textura, em pixels
    public int Nos;              // quantidade de objetos na hierarquia

    /// <summary>Motivos pelos quais o modelo é pesado (vazio = ok).</summary>
    public string AvisoPeso = "";
    public bool Pesado => AvisoPeso.Length > 0;

    public string Resumo =>
        $"{Triangulos / 1000f:0.#} mil triângulos · {Malhas} malha(s) · {Materiais} material(is)" +
        (MalhasAnimadas > 0 ? $" · {Ossos} ossos" : "") +
        (MaiorTextura > 0 ? $" · textura {MaiorTextura}px" : "");
}

/// <summary>
/// Carrega GLB em tempo de execução com o pacote Unity glTFast (com.unity.cloud.gltfast).
///
/// - Cada arquivo é lido uma vez só; as cópias na cena são clones do molde.
/// - Animações são importadas para o sistema "Animation" legado, que é o único que
///   funciona em tempo de execução sem Animator Controller. TemAnimacao diz se o GLB tem clipes.
/// - Os recursos (malhas, materiais, texturas, clipes) pertencem a este importador:
///   chamar Dispose() só quando a cena for descarregada.
/// </summary>
public sealed class ImportadorGlb : IDisposable
{
    private readonly Transform raizMoldes;
    private readonly Dictionary<string, Task<ModeloGlb>> cache = new Dictionary<string, Task<ModeloGlb>>();
    private readonly List<GltfImport> importacoes = new List<GltfImport>();
    private bool descartado;

    public ImportadorGlb(Transform dono)
    {
        var go = new GameObject("MoldesGlb");
        go.SetActive(false); // moldes nunca aparecem
        go.transform.SetParent(dono, false);
        raizMoldes = go.transform;
    }

    /// <summary>Carrega (ou devolve do cache). Retorna null se o arquivo não puder ser lido.</summary>
    public Task<ModeloGlb> CarregarAsync(string caminho)
    {
        caminho = Path.GetFullPath(caminho);
        if (!cache.TryGetValue(caminho, out var tarefa))
        {
            tarefa = CarregarInterno(caminho);
            cache[caminho] = tarefa;
        }
        return tarefa;
    }

    /// <summary>Desmarcar para inspecionar a hierarquia interna dos modelos no Editor.</summary>
    public static bool EsconderNaHierarquia = true;

    /// <summary>Cria uma cópia do modelo como filha de "pai".</summary>
    public static GameObject Instanciar(ModeloGlb modelo, Transform pai)
    {
        var copia = Object.Instantiate(modelo.Molde, pai, false);
        copia.name = "Modelo";
        // Cada cópia traz todos os nós/ossos do GLB. No Editor, a janela Hierarchy listando
        // milhares de objetos pesa (e gera lixo para o GC) a cada repintura. Na build não muda nada.
        if (EsconderNaHierarquia) copia.hideFlags |= HideFlags.HideInHierarchy;
        copia.SetActive(true);
        return copia;
    }

    public void Dispose()
    {
        if (descartado) return;
        descartado = true;

        foreach (var g in importacoes) g.Dispose();
        importacoes.Clear();
        cache.Clear();

        if (raizMoldes != null) Object.Destroy(raizMoldes.gameObject);
    }

    // ------------------------------------------------------------------ interno

    private async Task<ModeloGlb> CarregarInterno(string caminho)
    {
        GltfImport gltf = null;
        try
        {
            if (!File.Exists(caminho))
            {
                Debug.LogWarning($"GLB não encontrado: {caminho}");
                return null;
            }

            byte[] bytes = await Task.Run(() => File.ReadAllBytes(caminho));
            if (descartado) return null;

            gltf = new GltfImport();
            var configImport = new ImportSettings
            {
                AnimationMethod = AnimationMethod.Legacy,
                GenerateMipMaps = true
            };

            if (!await gltf.LoadGltfBinary(bytes, new Uri(caminho), configImport) || descartado)
            {
                Debug.LogWarning($"glTFast não conseguiu ler: {caminho}");
                gltf.Dispose();
                return null;
            }

            // Molde: Molde (identidade) > Ajuste (escala/offset de normalização) > conteúdo do glTF
            var molde = new GameObject(Path.GetFileNameWithoutExtension(caminho));
            molde.transform.SetParent(raizMoldes, false);
            var ajuste = new GameObject("Ajuste").transform;
            ajuste.SetParent(molde.transform, false);

            var instanciador = new GameObjectInstantiator(gltf, ajuste,
                settings: new InstantiationSettings { SceneObjectCreation = SceneObjectCreation.Always });

            if (!await gltf.InstantiateMainSceneAsync(instanciador) || descartado)
            {
                Debug.LogWarning($"glTFast não conseguiu instanciar: {caminho}");
                Object.Destroy(molde);
                gltf.Dispose();
                return null;
            }

            importacoes.Add(gltf);

            // --- Animação
            var clipes = gltf.GetAnimationClips();
            var nomes = new List<string>();
            if (clipes != null)
                foreach (var c in clipes)
                    if (c != null) nomes.Add(c.name);

            var animacao = molde.GetComponentInChildren<Animation>(true);
            if (animacao != null)
            {
                animacao.playAutomatically = true;
                animacao.wrapMode = WrapMode.Loop;
                foreach (AnimationState estado in animacao) estado.wrapMode = WrapMode.Loop;
            }

            // --- Normalização: maior dimensão = 1, pivô no centro da base
            Bounds b = CalcularLimites(molde.transform);
            float maior = Mathf.Max(b.size.x, b.size.y, b.size.z);
            if (maior < 1e-5f) maior = 1f;
            float s = 1f / maior;

            ajuste.localScale = Vector3.one * s;
            ajuste.localPosition = -s * new Vector3(b.center.x, b.min.y, b.center.z);

            // Malhas animadas saem da caixa da pose original e sumiriam nas bordas da tela.
            // "updateWhenOffscreen" resolveria, mas recalcula a caixa TODO frame para cada cópia
            // (caro com muitos ossos). Uma caixa fixa com folga resolve sem custo.
            foreach (var smr in molde.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                smr.updateWhenOffscreen = false;
                var lb = smr.localBounds;
                lb.Expand(lb.size.magnitude);
                smr.localBounds = lb;
            }

            // Não anima o que não está sendo desenhado.
            if (animacao != null) animacao.cullingType = AnimationCullingType.BasedOnRenderers;

            var tamanho = b.size * s;
            var limites = new Bounds(new Vector3(0f, tamanho.y * 0.5f, 0f), tamanho);

            var modelo = new ModeloGlb
            {
                Caminho = caminho,
                Molde = molde,
                TemAnimacao = nomes.Count > 0 && animacao != null,
                Animacoes = nomes.ToArray(),
                Limites = limites
            };
            MedirCusto(modelo);
            if (modelo.Pesado)
                Debug.LogWarning($"[GLB] {Path.GetFileName(caminho)} é pesado: {modelo.AvisoPeso} ({modelo.Resumo})");
            else
                Debug.Log($"[GLB] {Path.GetFileName(caminho)}: {modelo.Resumo}");
            return modelo;
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            gltf?.Dispose();
            return null;
        }
    }

    /// <summary>
    /// Conta o que pesa para desenhar uma cópia. Com 10 cópias na tela, tudo isso é multiplicado por 10
    /// (e de novo pelas sombras). Os limites abaixo são para 10 cópias rodando liso num PC comum.
    /// </summary>
    private static void MedirCusto(ModeloGlb m)
    {
        var raiz = m.Molde.transform;
        var materiais = new HashSet<Material>();
        var texturas = new HashSet<Texture>();

        void Contar(Mesh malha, Material[] mats)
        {
            if (malha != null)
                for (int i = 0; i < malha.subMeshCount; i++)
                    m.Triangulos += (int)(malha.GetIndexCount(i) / 3);
            if (mats != null) foreach (var mat in mats) if (mat != null) materiais.Add(mat);
        }

        foreach (var mr in raiz.GetComponentsInChildren<MeshRenderer>(true))
        {
            m.Malhas++;
            Contar(mr.TryGetComponent(out MeshFilter mf) ? mf.sharedMesh : null, mr.sharedMaterials);
        }
        foreach (var smr in raiz.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            m.Malhas++;
            m.MalhasAnimadas++;
            m.Ossos += smr.bones != null ? smr.bones.Length : 0;
            Contar(smr.sharedMesh, smr.sharedMaterials);
        }

        foreach (var mat in materiais)
            foreach (int id in mat.GetTexturePropertyNameIDs())
            {
                var tex = mat.GetTexture(id);
                if (tex != null && texturas.Add(tex))
                    m.MaiorTextura = Mathf.Max(m.MaiorTextura, Mathf.Max(tex.width, tex.height));
            }

        m.Materiais = materiais.Count;
        m.Nos = raiz.GetComponentsInChildren<Transform>(true).Length;

        var motivos = new List<string>();
        if (m.Triangulos > 30000) motivos.Add($"{m.Triangulos / 1000}k triângulos por cópia (ideal < 30k)");
        if (m.Malhas > 15) motivos.Add($"{m.Malhas} malhas separadas (ideal < 15)");
        if (m.Materiais > 8) motivos.Add($"{m.Materiais} materiais (ideal < 8)");
        if (m.Ossos > 120) motivos.Add($"{m.Ossos} ossos (ideal < 120)");
        if (m.MaiorTextura > 2048) motivos.Add($"textura de {m.MaiorTextura}px (ideal até 2048)");
        m.AvisoPeso = string.Join("; ", motivos);
    }

    /// <summary>
    /// Caixa envolvente calculada pelas malhas (Renderer.bounds não é confiável em objetos inativos).
    /// </summary>
    private static Bounds CalcularLimites(Transform raiz)
    {
        bool achou = false;
        var limites = new Bounds();
        Matrix4x4 paraRaiz = raiz.worldToLocalMatrix;

        void Incluir(Mesh malha, Transform t)
        {
            if (malha == null) return;
            var mb = malha.bounds;
            var m = paraRaiz * t.localToWorldMatrix;
            for (int i = 0; i < 8; i++)
            {
                var canto = mb.center + Vector3.Scale(mb.extents, new Vector3(
                    (i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                var p = m.MultiplyPoint3x4(canto);
                if (!achou) { limites = new Bounds(p, Vector3.zero); achou = true; }
                else limites.Encapsulate(p);
            }
        }

        foreach (var mf in raiz.GetComponentsInChildren<MeshFilter>(true))
            Incluir(mf.sharedMesh, mf.transform);

        foreach (var smr in raiz.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            Incluir(smr.sharedMesh, smr.transform);

        return achou ? limites : new Bounds(Vector3.up * 0.5f, Vector3.one);
    }
}
