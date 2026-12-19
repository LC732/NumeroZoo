using System.Collections.Generic;
using UnityEngine;

/// <summary>Onde o bicho fica apoiado. Os três primeiros são para os ambientes originais.</summary>
public enum TipoSuporte
{
    Nenhum = 0,
    Pedra = 1,       // coluna de pedra com musgo
    Toco = 2,        // toco de árvore
    PosteNinho = 3,  // poste de madeira com ninho
    Buraco = 4,      // toca no paredão / buraco no tronco (ambientes procedurais)
    Galho = 5        // galho saindo do tronco (ambiente Tronco)
}

/// <summary>
/// Suporte ou buraco que acompanha um modelo (fica na raiz do ModeloInstanciado).
///
/// As peças NÃO são filhas do modelo: assim o "Flutuar" não leva o suporte junto e o buraco
/// continua no lugar quando o bicho some. Elas seguem a pose salva (Dados), e são refeitas
/// sempre que o modelo é movido, redimensionado ou trocado de suporte.
///
/// - Pedra/Toco/Poste: só aparecem junto com o bicho; a altura vai do pé dele até o chão.
/// - Buraco (toca): a malha do paredão/tronco é afundada (SuperficieDeformavel) e uma moldura com
///   túnel e fundo é colocada na boca. A moldura esconde as facetas da deformação e garante espaço
///   livre em volta do bicho; ele fica inteiro visível, dentro da toca. Sempre visível.
/// - Galho: fica sempre visível.
///
/// AJUSTES FINOS: cores e proporções de cada tipo estão nos métodos Montar* e Posicionar* abaixo.
/// </summary>
[DisallowMultipleComponent]
public class AcessorioModelo : MonoBehaviour
{
    private ModeloInstanciado modelo;
    private AmbienteProcedural ambiente;
    private GameObject visual;
    private TipoSuporte construido = TipoSuporte.Nenhum;
    private readonly List<Transform> pecas = new List<Transform>();
    private bool sempreVisivel;

    // moldura da toca (malha própria, refeita só quando o tamanho muda)
    private Mesh malhaMoldura;
    private Vector4 medidasMoldura;

    public void Configurar(ModeloInstanciado dono, AmbienteProcedural amb)
    {
        modelo = dono;
        ambiente = amb;
        Atualizar();
    }

    private void OnEnable() { if (visual != null && !sempreVisivel) visual.SetActive(true); }
    private void OnDisable() { if (visual != null && !sempreVisivel) visual.SetActive(false); }
    private void OnDestroy()
    {
        if (visual != null) Destroy(visual);
        if (construido == TipoSuporte.Buraco && ambiente != null) ambiente.RemoverBuraco(this);
        if (malhaMoldura != null) Destroy(malhaMoldura);
    }

    // ------------------------------------------------------------------ atualização

    public void Atualizar()
    {
        if (modelo == null || modelo.Dados == null) return;
        var tipo = modelo.Dados.suporte;

        // Buraco e galho só existem com um ambiente procedural (precisam da superfície).
        if ((tipo == TipoSuporte.Buraco || tipo == TipoSuporte.Galho) && ambiente == null) tipo = TipoSuporte.Nenhum;
        // suporte que o ambiente não tem (ex.: toca no Campo) vira o padrão dele
        if (ambiente != null && System.Array.IndexOf(ambiente.SuportesDisponiveis, tipo) < 0) tipo = ambiente.SuportePadrao;

        bool temPecas = tipo != TipoSuporte.Nenhum;
        if (tipo != construido || (temPecas && visual == null))
            Montar(tipo);

        Physics.SyncTransforms();
        Medidas(out var pe, out float largura, out float profundidade, out float alturaModelo);

        if (visual == null) return;
        if (construido == TipoSuporte.Buraco)
        {
            PosicionarToca(pe, largura, profundidade, alturaModelo);
            return;
        }
        float raio = 0.5f * Mathf.Max(largura, profundidade) * 1.1f + 0.02f;

        switch (construido)
        {
            case TipoSuporte.Pedra: PosicionarPedra(pe, raio, alturaModelo); break;
            case TipoSuporte.Toco: PosicionarToco(pe, raio, alturaModelo); break;
            case TipoSuporte.PosteNinho: PosicionarPoste(pe, raio, alturaModelo); break;
            case TipoSuporte.Galho: PosicionarGalho(pe, raio, profundidade, alturaModelo); break;
        }
    }

    /// <summary>Pé do modelo (pivô no centro da base) e tamanho, pela pose salva.</summary>
    private void Medidas(out Vector3 pe, out float largura, out float profundidade, out float altura)
    {
        var pai = modelo.transform.parent;
        pe = pai != null ? pai.TransformPoint(modelo.Dados.posicao) : modelo.Dados.posicao;
        var tam = modelo.Modelo.Limites.size * modelo.Dados.escala;
        largura = Mathf.Max(tam.x, 0.05f);
        profundidade = Mathf.Max(tam.z, 0.05f);
        altura = Mathf.Max(tam.y, 0.05f);
    }

    private float AlturaAteOChao(Vector3 pe, float alturaModelo)
    {
        if (FisicaCena.AlturaDoChao(pe, out float y) && y < pe.y) return Mathf.Max(0.05f, pe.y - y);
        return alturaModelo * 1.5f; // sem chão embaixo: um tamanho razoável
    }

    // ------------------------------------------------------------------ construção das peças

    private void Montar(TipoSuporte tipo)
    {
        if (construido == TipoSuporte.Buraco && ambiente != null) ambiente.RemoverBuraco(this);
        if (visual != null) Destroy(visual);
        visual = null;
        pecas.Clear();
        construido = tipo;
        if (tipo == TipoSuporte.Nenhum) return;

        visual = new GameObject($"Suporte_{tipo}_{modelo.name}");
        visual.transform.SetParent(modelo.transform.parent, false);
        sempreVisivel = tipo == TipoSuporte.Galho || tipo == TipoSuporte.Buraco;

        switch (tipo)
        {
            case TipoSuporte.Pedra:
                Peca(MalhaLowPoly.Prisma(7, 1.25f, 1f, 0.12f, 11), "#A3AECB");    // 0 corpo
                Peca(MalhaLowPoly.Prisma(7, 1.1f, 1f, 0.1f, 12), "#6CCB4A");      // 1 musgo
                Peca(MalhaLowPoly.Rocha(13, 0.3f), "#8E9AB8");                    // 2 pedrinha
                Peca(MalhaLowPoly.Rocha(14, 0.3f), "#B5BFD8");                    // 3 pedrinha
                break;

            case TipoSuporte.Toco:
                Peca(MalhaLowPoly.Prisma(9, 1.15f, 1f, 0.06f, 21), "#A0612F");    // 0 casca
                Peca(MalhaLowPoly.Prisma(9, 1f, 1f, 0.04f, 22), "#F0B86E");       // 1 anel claro
                Peca(MalhaLowPoly.Prisma(9, 1f, 1f, 0.04f, 23), "#C98A4B");       // 2 miolo
                Peca(MalhaLowPoly.Rocha(24, 0.3f), "#7ED957");                    // 3 tufo de grama
                break;

            case TipoSuporte.PosteNinho:
                Peca(MalhaLowPoly.Prisma(6, 1f, 0.8f), "#7A4A24");                // 0 poste
                Peca(MalhaLowPoly.Prisma(10, 1f, 1f), "#5E3A1E");                 // 1 fundo do ninho
                Peca(MalhaLowPoly.Toro(10, 5, 0.3f), "#D9A35B");                  // 2 ninho
                for (int i = 0; i < 6; i++)
                    Peca(MalhaLowPoly.Prisma(4, 1f, 0.6f), i % 2 == 0 ? "#8A5A2B" : "#B07A3C"); // 3..8 gravetos
                break;

            case TipoSuporte.Buraco:
                {
                    // uma peça com 3 materiais: moldura, paredes internas, fundo (a malha vem depois)
                    var go = new GameObject("Toca");
                    go.transform.SetParent(visual.transform, false);
                    go.AddComponent<MeshFilter>();
                    var cores = ambiente.CoresToca;
                    var mr = go.AddComponent<MeshRenderer>();
                    mr.sharedMaterials = Paleta.Mats(cores);
                    // a moldura não faz sombra dentro da toca, para o bicho ficar bem iluminado
                    mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    pecas.Add(go.transform);
                    medidasMoldura = Vector4.zero;
                    break;
                }

            case TipoSuporte.Galho:
                Peca(MalhaLowPoly.Prisma(6, 1f, 0.55f, 0.08f, 41), "#8B5A2B");    // 0 galho
                Peca(MalhaLowPoly.Rocha(42, 0.3f), "#7ED957");                    // 1 folhas
                Peca(MalhaLowPoly.Rocha(43, 0.3f), "#4CAF50");                    // 2 folhas
                Peca(MalhaLowPoly.Prisma(5, 1f, 0.5f), "#6E3F1F");                // 3 galhinho
                break;
        }

        visual.SetActive(sempreVisivel || gameObject.activeInHierarchy);
    }

    private void Peca(Mesh malha, string cor)
    {
        var go = new GameObject("Peca");
        go.transform.SetParent(visual.transform, false);
        go.AddComponent<MeshFilter>().sharedMesh = malha;
        go.AddComponent<MeshRenderer>().sharedMaterial = Paleta.Mat(cor);
        pecas.Add(go.transform);
    }

    private void Pose(int i, Vector3 posicao, Quaternion rotacao, Vector3 escala)
    {
        if (i >= pecas.Count) return;
        pecas[i].SetPositionAndRotation(posicao, rotacao);
        pecas[i].localScale = escala;
    }

    /// <summary>
    /// Altura (mundo) onde a base do suporte deve começar: abaixo do ponto MAIS BAIXO do chão sob a
    /// base inteira (centro + contorno), e ainda um pouco enterrada. Assim, em chão torto ou ondulado,
    /// o fundo reto atravessa o terreno e nunca sobra vão embaixo.
    /// </summary>
    private float BaseEnterrada(Vector3 pe, float raioBase, float alturaModelo)
    {
        float menor = pe.y - AlturaAteOChao(pe, alturaModelo);
        for (int i = 0; i < 10; i++)
        {
            float a = i * Mathf.PI * 2f / 10f;
            var p = pe + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * raioBase * 1.15f;
            if (FisicaCena.AlturaDoChao(p, out float y) && y < pe.y) menor = Mathf.Min(menor, y);
        }
        return menor - Mathf.Max(0.03f, raioBase * 0.2f);
    }

    /// <summary>Chão embaixo de um enfeite solto (pedrinha, tufo), um pouco enterrado.</summary>
    private float ChaoEm(Vector3 p, float padrao, float enterrar)
    {
        return (FisicaCena.AlturaDoChao(p, out float y) && y < p.y ? y : padrao) - enterrar;
    }

    // ------------------------------------------------------------------ posições (ambientes originais)

    private void PosicionarPedra(Vector3 pe, float r, float alturaModelo)
    {
        float chao = pe.y - AlturaAteOChao(pe, alturaModelo);
        float base_ = BaseEnterrada(pe, r * 1.25f, alturaModelo);
        float h = pe.y - base_;
        Pose(0, new Vector3(pe.x, base_, pe.z), Quaternion.identity, new Vector3(r, h, r));
        Pose(1, new Vector3(pe.x, pe.y - r * 0.14f, pe.z), Quaternion.Euler(0, 20, 0), new Vector3(r * 1.02f, r * 0.16f, r * 1.02f));
        var p2 = new Vector3(pe.x + r * 1.15f, pe.y, pe.z + r * 0.3f);
        var p3 = new Vector3(pe.x - r * 1.05f, pe.y, pe.z - r * 0.4f);
        p2.y = ChaoEm(p2, chao, r * 0.05f) + r * 0.12f;
        p3.y = ChaoEm(p3, chao, r * 0.05f) + r * 0.1f;
        Pose(2, p2, Quaternion.Euler(0, 40, 0), Vector3.one * r * 0.35f);
        Pose(3, p3, Quaternion.Euler(0, 110, 0), Vector3.one * r * 0.28f);
    }

    private void PosicionarToco(Vector3 pe, float r, float alturaModelo)
    {
        float chao = pe.y - AlturaAteOChao(pe, alturaModelo);
        float base_ = BaseEnterrada(pe, r * 1.15f, alturaModelo);
        float h = pe.y - base_;
        Pose(0, new Vector3(pe.x, base_, pe.z), Quaternion.identity, new Vector3(r, h, r));
        Pose(1, new Vector3(pe.x, pe.y - r * 0.02f, pe.z), Quaternion.identity, new Vector3(r * 0.97f, r * 0.05f, r * 0.97f));
        Pose(2, new Vector3(pe.x, pe.y - r * 0.01f, pe.z), Quaternion.identity, new Vector3(r * 0.55f, r * 0.06f, r * 0.55f));
        var p3 = new Vector3(pe.x + r * 1.1f, pe.y, pe.z - r * 0.2f);
        p3.y = ChaoEm(p3, chao, r * 0.04f) + r * 0.1f;
        Pose(3, p3, Quaternion.identity, new Vector3(r * 0.4f, r * 0.25f, r * 0.4f));
    }

    private void PosicionarPoste(Vector3 pe, float r, float alturaModelo)
    {
        float base_ = BaseEnterrada(pe, r * 0.12f, alturaModelo);
        float h = pe.y - base_;
        Pose(0, new Vector3(pe.x, base_, pe.z), Quaternion.identity, new Vector3(r * 0.12f, h, r * 0.12f));
        Pose(1, new Vector3(pe.x, pe.y - r * 0.14f, pe.z), Quaternion.identity, new Vector3(r * 0.85f, r * 0.12f, r * 0.85f));
        Pose(2, new Vector3(pe.x, pe.y + r * 0.02f, pe.z), Quaternion.Euler(0, 15, 0), new Vector3(r, r * 0.9f, r));
        for (int i = 0; i < 6; i++)
        {
            float a = i * 60f + 10f;
            var dir = Quaternion.Euler(0, a, 0) * Vector3.forward;
            var rot = Quaternion.LookRotation(dir) * Quaternion.Euler(72f, 0, 0); // quase deitado, apontando para fora
            Pose(3 + i, pe + dir * r * 0.55f + Vector3.down * r * 0.05f, rot, new Vector3(r * 0.05f, r * 0.75f, r * 0.05f));
        }
    }

    // ------------------------------------------------------------------ posições (ambientes procedurais)

    private void PosicionarToca(Vector3 pe, float largura, float profundidade, float alturaModelo)
    {
        var t = ambiente.DefinirBuraco(this, pe, largura, profundidade, alturaModelo, out var boca, out var fora);

        // Túnel: refaz a malha só se o tamanho mudou (arrastar só move).
        // Arco: o aro copia a superfície em volta, então refaz sempre (malha pequena).
        var medidas = new Vector4(t.rxTubo, t.ryTubo, t.profundidade, t.saliencia);
        bool segueSuperficie = ambiente.Formato == AmbienteProcedural.FormatoToca.Arco;
        if (malhaMoldura == null || segueSuperficie || (medidas - medidasMoldura).sqrMagnitude > 1e-6f)
        {
            if (malhaMoldura != null) Destroy(malhaMoldura);
            malhaMoldura = ambiente.MalhaToca(t, boca, fora, modelo.Dados.id.GetHashCode());
            pecas[0].GetComponent<MeshFilter>().sharedMesh = malhaMoldura;
            medidasMoldura = medidas;
        }

        pecas[0].SetPositionAndRotation(boca, AmbienteProcedural.RotacaoToca(fora));
        pecas[0].localScale = Vector3.one;
    }

    private void PosicionarGalho(Vector3 pe, float r, float profundidade, float alturaModelo)
    {
        // Ponto do tronco atrás do pé do bicho
        ambiente.PontoDaSuperficie(pe + Vector3.up * 0.02f, out var s, out var n);
        var nh = new Vector3(n.x, 0f, n.z);
        nh = nh.sqrMagnitude < 1e-4f ? n : nh.normalized;

        float grossura = alturaModelo * 0.07f + r * 0.15f;
        float frente = Vector3.Dot(pe - s, nh);
        float comprimento = Mathf.Max(frente, 0f) + r * 1.3f;
        Vector3 inicio = new Vector3(s.x, pe.y - grossura, s.z) - nh * grossura; // começa um pouco dentro do tronco
        var rot = Quaternion.LookRotation(nh, Vector3.up) * Quaternion.Euler(90f, 0f, 0f);

        Pose(0, inicio, rot, new Vector3(grossura, comprimento + grossura, grossura));
        Vector3 ponta = inicio + nh * (comprimento + grossura);
        var lado = Vector3.Cross(Vector3.up, nh).normalized;
        Pose(1, ponta + lado * r * 0.3f + Vector3.up * r * 0.15f, Quaternion.identity, new Vector3(r * 0.55f, r * 0.4f, r * 0.5f));
        Pose(2, ponta - lado * r * 0.35f + Vector3.up * r * 0.05f, Quaternion.Euler(0, 40, 0), new Vector3(r * 0.45f, r * 0.35f, r * 0.45f));
        var rotGalhinho = Quaternion.LookRotation(nh + lado * 0.8f + Vector3.up * 0.5f) * Quaternion.Euler(90f, 0f, 0f);
        Pose(3, inicio + nh * comprimento * 0.55f, rotGalhinho, new Vector3(grossura * 0.45f, r * 0.7f, grossura * 0.45f));
    }
}
