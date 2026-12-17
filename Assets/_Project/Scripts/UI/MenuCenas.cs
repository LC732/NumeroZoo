using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Menu em lista das cenas: as 3 cenas do jogo no topo, o botão "Criar Cena" e,
/// abaixo, as cenas criadas pelo usuário com Jogar / Editar / Renomear / Duplicar / Apagar.
///
/// Uso: colocar em qualquer GameObject da cena MenuPrincipal.
/// - Sem "area": cria um Canvas próprio ocupando a tela.
/// - Com "area": desenha a lista dentro desse RectTransform (ex.: no lugar dos botões antigos).
/// </summary>
public class MenuCenas : MonoBehaviour
{
    [Tooltip("Opcional. Vazio = Canvas próprio em tela cheia.")]
    [SerializeField] private RectTransform area;
    [Tooltip("Ordem do Canvas próprio. Deixar abaixo do diálogo de consentimento da câmera.")]
    [SerializeField] private int ordemCanvas = 10;
    [SerializeField] private bool abrirAoIniciar = true;
    [SerializeField] private string titulo = "Escolher cena";
    [Tooltip("Objetos escondidos enquanto a lista está aberta (ex.: os botões antigos Aquário/Jardim/Cerrado).")]
    [SerializeField] private GameObject[] esconderEnquantoAberto = Array.Empty<GameObject>();

    private Canvas canvasProprio;
    private Transform raizModais;
    private GameObject painel;
    private RectTransform conteudo;

    // ------------------------------------------------------------------ ciclo de vida

    private void Start()
    {
        try { RepositorioCenas.LimparModelosOrfaos(); }
        catch (Exception e) { Debug.LogWarning("Limpeza de modelos falhou: " + e.Message); }

        Construir();
        if (abrirAoIniciar) Abrir(); else Fechar();
    }

    private void OnDestroy()
    {
        if (canvasProprio != null) Destroy(canvasProprio.gameObject);
    }

    public void Abrir()
    {
        if (painel == null) Construir();
        painel.SetActive(true);
        foreach (var go in esconderEnquantoAberto) if (go != null) go.SetActive(false);
        Atualizar();
    }

    public void Fechar()
    {
        if (painel != null) painel.SetActive(false);
        foreach (var go in esconderEnquantoAberto) if (go != null) go.SetActive(true);
    }

    // ------------------------------------------------------------------ construção

    private void Construir()
    {
        if (painel != null) return;

        RectTransform rtPainel;
        if (area == null)
        {
            canvasProprio = UIFabrica.CriarCanvas("MenuCenasUI", ordemCanvas);
            raizModais = canvasProprio.transform;

            var fundo = UIFabrica.CriarImagem(canvasProprio.transform, new Color(0, 0, 0, 0.35f), "MenuCenas");
            UIFabrica.Esticar(fundo.rectTransform);
            painel = fundo.gameObject;

            var caixa = UIFabrica.CriarImagem(fundo.transform, UIFabrica.CorPainel, "Caixa");
            rtPainel = caixa.rectTransform;
            rtPainel.anchorMin = rtPainel.anchorMax = rtPainel.pivot = new Vector2(0.5f, 0.5f);
            rtPainel.sizeDelta = new Vector2(1400, 940);
        }
        else
        {
            var canvasPai = area.GetComponentInParent<Canvas>();
            raizModais = canvasPai != null ? canvasPai.rootCanvas.transform : area;

            var caixa = UIFabrica.CriarImagem(area, UIFabrica.CorPainel, "MenuCenas");
            rtPainel = caixa.rectTransform;
            UIFabrica.Esticar(rtPainel);
            painel = caixa.gameObject;
        }

        var v = rtPainel.gameObject.AddComponent<VerticalLayoutGroup>();
        v.padding = new RectOffset(28, 28, 24, 24);
        v.spacing = 14;
        v.childControlWidth = v.childControlHeight = true;
        v.childForceExpandWidth = true;
        v.childForceExpandHeight = false;

        var t = UIFabrica.CriarTexto(rtPainel, titulo, 40, UIFabrica.CorTexto, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
        UIFabrica.Layout(t, altura: 56);

        var lista = UIFabrica.CriarLista(rtPainel, out conteudo, 10);
        UIFabrica.Layout(lista, flexAltura: 1);
    }

    // ------------------------------------------------------------------ lista

    public void Atualizar()
    {
        if (conteudo == null) return;
        UIFabrica.Limpar(conteudo);

        Secao("Cenas do jogo");
        foreach (var fixa in CenasFixas.Todas)
            LinhaFixa(fixa);

        var criar = UIFabrica.CriarBotao(conteudo, "+  Criar Cena", AbrirDialogoCriar, UIFabrica.CorDestaque, 0, 66, 28);
        UIFabrica.Layout(criar, altura: 66);

        List<DadosCena> cenas;
        try { cenas = RepositorioCenas.Listar(); }
        catch (Exception e)
        {
            Secao("Minhas cenas");
            Texto("Erro ao ler as cenas: " + e.Message);
            return;
        }

        Secao($"Minhas cenas ({cenas.Count})");
        if (cenas.Count == 0)
            Texto("Nenhuma cena criada ainda. Usar \"Criar Cena\" para montar uma com seus próprios modelos .glb.");
        else
            foreach (var c in cenas) LinhaPersonalizada(c);
    }

    private void Secao(string texto)
    {
        var t = UIFabrica.CriarTexto(conteudo, texto, 26, UIFabrica.CorTextoSuave, TextAlignmentOptions.BottomLeft, FontStyles.Bold);
        UIFabrica.Layout(t, altura: 50);
    }

    private void Texto(string texto)
    {
        var t = UIFabrica.CriarTexto(conteudo, texto, 22, UIFabrica.CorTextoSuave);
        t.textWrappingMode = TextWrappingModes.Normal;
        UIFabrica.Layout(t, altura: 60);
    }

    private RectTransform NovaLinha(out RectTransform colunaTexto, string nome, string detalhe)
    {
        var fundo = UIFabrica.CriarImagem(conteudo, UIFabrica.CorLinha, "Item");
        var h = fundo.gameObject.AddComponent<HorizontalLayoutGroup>();
        h.padding = new RectOffset(18, 14, 10, 10);
        h.spacing = 10;
        h.childAlignment = TextAnchor.MiddleLeft;
        h.childControlWidth = h.childControlHeight = true;
        h.childForceExpandWidth = h.childForceExpandHeight = false;
        UIFabrica.Layout(fundo, altura: 88);

        colunaTexto = UIFabrica.CriarColuna(fundo.transform, 2);
        UIFabrica.Layout(colunaTexto, 200, 68, 1);
        var n = UIFabrica.CriarTexto(colunaTexto, nome, 28, UIFabrica.CorTexto, TextAlignmentOptions.BottomLeft, FontStyles.Bold);
        UIFabrica.Layout(n, altura: 36);
        var d = UIFabrica.CriarTexto(colunaTexto, detalhe, 20, UIFabrica.CorTextoSuave, TextAlignmentOptions.TopLeft);
        UIFabrica.Layout(d, altura: 28);

        return (RectTransform)fundo.transform;
    }

    private void LinhaFixa(CenasFixas.Info info)
    {
        var linha = NovaLinha(out _, info.titulo, info.descricao);
        UIFabrica.CriarBotao(linha, "Jogar", () => SessaoCena.AbrirFixa(info.cena), UIFabrica.CorDestaque, 150, 60, 26);
    }

    private void LinhaPersonalizada(DadosCena cena)
    {
        bool baseOk = SessaoCena.CenaBaseDisponivel(cena.cenaBase);
        int animais = cena.ContarAnimais();

        string detalhe = $"{CenasFixas.Titulo(cena.cenaBase)}  ·  {animais} animal(is)  ·  editada em {cena.DataModificacao:dd/MM/yyyy HH:mm}";
        if (!baseOk) detalhe += "  ·  <color=#FF8A80>ambiente não encontrado</color>";

        var linha = NovaLinha(out _, cena.nome, detalhe);

        var jogar = UIFabrica.CriarBotao(linha, "Jogar", () => Jogar(cena), UIFabrica.CorDestaque, 130, 60);
        var editar = UIFabrica.CriarBotao(linha, "Editar", () => SessaoCena.Editar(cena), UIFabrica.CorAzul, 130, 60);
        jogar.interactable = editar.interactable = baseOk;

        UIFabrica.CriarBotao(linha, "Renomear", () => Renomear(cena), null, -1, 60);
        UIFabrica.CriarBotao(linha, "Duplicar", () => Duplicar(cena), null, -1, 60);
        UIFabrica.CriarBotao(linha, "Apagar", () => Apagar(cena), UIFabrica.CorPerigo, -1, 60);
    }

    // ------------------------------------------------------------------ ações

    private void Jogar(DadosCena cena)
    {
        if (cena.ContarAnimais() == 0)
        {
            UIFabrica.Confirmar(raizModais, "Cena sem animais",
                $"\"{cena.nome}\" ainda não tem nenhum animal. Abrir o editor?",
                "Editar", () => SessaoCena.Editar(cena), UIFabrica.CorAzul);
            return;
        }
        SessaoCena.Jogar(cena);
    }

    private void Renomear(DadosCena cena)
    {
        UIFabrica.PedirTexto(raizModais, "Renomear cena", "Nome da cena", cena.nome, "Salvar", novo =>
        {
            Executar(() => RepositorioCenas.Renomear(cena.id, novo));
            Atualizar();
        }, RepositorioCenas.TamanhoMaximoNome);
    }

    private void Duplicar(DadosCena cena)
    {
        Executar(() => RepositorioCenas.Duplicar(cena.id));
        Atualizar();
    }

    private void Apagar(DadosCena cena)
    {
        UIFabrica.Confirmar(raizModais, "Apagar cena",
            $"Apagar \"{cena.nome}\"? Essa ação não pode ser desfeita.",
            "Apagar", () =>
            {
                Executar(() => RepositorioCenas.Apagar(cena.id));
                Atualizar();
            }, UIFabrica.CorPerigo);
    }

    private void AbrirDialogoCriar()
    {
        var modal = UIFabrica.CriarModal(raizModais, "Criar cena", out var corpo, 820);

        var rotuloNome = UIFabrica.CriarTexto(corpo, "Nome", 22, UIFabrica.CorTextoSuave);
        UIFabrica.Layout(rotuloNome, altura: 30);
        var campo = UIFabrica.CriarInput(corpo, "Nome da cena", RepositorioCenas.SugerirNome(), RepositorioCenas.TamanhoMaximoNome);

        var rotuloBase = UIFabrica.CriarTexto(corpo, "Ambiente (cenário, câmera e sons vêm dele)", 22, UIFabrica.CorTextoSuave);
        UIFabrica.Layout(rotuloBase, altura: 30);

        string escolhida = CenasFixas.Todas[0].cena;
        var botoes = new List<(Button botao, string cena)>();
        var linhaBase = UIFabrica.CriarLinha(corpo, 10, 60);
        foreach (var fixa in CenasFixas.Todas)
        {
            string cenaUnity = fixa.cena;
            var b = UIFabrica.CriarBotao(linhaBase, fixa.titulo, null, null, 0, 58);
            UIFabrica.Layout(b, 0, -1, 1);
            b.onClick.AddListener(() => { escolhida = cenaUnity; Pintar(); });
            botoes.Add((b, cenaUnity));
        }
        Pintar();

        var rodape = UIFabrica.CriarRodape(corpo);
        UIFabrica.CriarBotao(rodape, "Cancelar", () => Destroy(modal));
        UIFabrica.CriarBotao(rodape, "Criar e editar", Criar, UIFabrica.CorDestaque);
        campo.onSubmit.AddListener(_ => Criar());

        void Pintar()
        {
            foreach (var (botao, cenaUnity) in botoes)
                UIFabrica.DefinirCor(botao, cenaUnity == escolhida ? UIFabrica.CorAzul : UIFabrica.CorBotao);
        }

        void Criar()
        {
            if (modal == null) return;
            if (!SessaoCena.CenaBaseDisponivel(escolhida))
            {
                UIFabrica.Mensagem(raizModais, "Ambiente indisponível",
                    $"A cena '{escolhida}' não está na lista de cenas da build (Build Profiles).");
                return;
            }

            DadosCena nova = null;
            if (!Executar(() => nova = RepositorioCenas.Criar(campo.text, escolhida))) return;
            Destroy(modal);
            SessaoCena.Editar(nova);
        }
    }

    /// <summary>Roda uma operação de disco mostrando o erro na tela, se houver.</summary>
    private bool Executar(Action acao)
    {
        try { acao(); return true; }
        catch (Exception e)
        {
            Debug.LogException(e);
            UIFabrica.Mensagem(raizModais, "Erro", e.Message);
            return false;
        }
    }
}
