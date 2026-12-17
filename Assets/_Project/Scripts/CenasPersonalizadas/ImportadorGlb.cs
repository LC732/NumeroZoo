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

    /// <summary>Cria uma cópia do modelo como filha de "pai".</summary>
    public static GameObject Instanciar(ModeloGlb modelo, Transform pai)
    {
        var copia = Object.Instantiate(modelo.Molde, pai, false);
        copia.name = "Modelo";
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

            // Malhas animadas saem da caixa original; sem isso somem nas bordas da tela.
            foreach (var smr in molde.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                smr.updateWhenOffscreen = true;

            var tamanho = b.size * s;
            var limites = new Bounds(new Vector3(0f, tamanho.y * 0.5f, 0f), tamanho);

            return new ModeloGlb
            {
                Caminho = caminho,
                Molde = molde,
                TemAnimacao = nomes.Count > 0 && animacao != null,
                Animacoes = nomes.ToArray(),
                Limites = limites
            };
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            gltf?.Dispose();
            return null;
        }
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
