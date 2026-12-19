using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

/// <summary>
/// Lista das cenas: as 3 cenas do jogo no topo, o botão "Criar Cena" e, abaixo,
/// as cenas criadas pelo usuário com Jogar / Editar / Renomear / Duplicar / Apagar.
///
/// O GeradorMenus coloca este componente no MenuPrincipal, desenhando dentro da área
/// onde antes ficavam os cartões. Assim o balão da câmera continua por cima de tudo.
/// Sem "area", cria um Canvas próprio em tela cheia.
/// </summary>
public class MenuCenas : MonoBehaviour
{
    [Tooltip("Onde a lista é desenhada. Vazio = Canvas próprio em tela cheia.")]
    [SerializeField] private RectTransform area;
    [Tooltip("Sprite de cantos arredondados (UI/Skin/UISprite). O GeradorMenus preenche.")]
    [SerializeField] private Sprite spriteArredondado;
    [Tooltip("Ordem do Canvas próprio (só sem 'area').")]
    [SerializeField] private int ordemCanvas = 10;
    [SerializeField] private bool abrirAoIniciar = true;
    [Tooltip("Título acima da lista. Vazio = sem título (o menu gerado já tem o seu).")]
    [SerializeField] private string titulo = "";
    [Tooltip("Objetos escondidos enquanto a lista está aberta.")]
    [SerializeField] private GameObject[] esconderEnquantoAberto = Array.Empty<GameObject>();

    [Tooltip("Quem carrega as cenas enquanto o menu estiver aberto (o GeradorMenus liga ao " +
             "MenuPrincipal.CarregarCena). Vazio = SceneManager.LoadScene.")]
    public UnityEvent<string> aoCarregarCena = new UnityEvent<string>();

    // Mesmas cores dos antigos cartões do GeradorMenus
    private static readonly Color[] CoresCenasFixas =
    {
        UIFabrica.Hex("#4FB3D9"), // Aquário
        UIFabrica.Hex("#F2B33D"), // Jardim
        UIFabrica.Hex("#8CC63F"), // Cerrado
    };

    private static readonly Color[] CoresProcedurais =
    {
        UIFabrica.Hex("#E0703C"), // Penhasco
        UIFabrica.Hex("#B8733A"), // Tronco
        UIFabrica.Hex("#6CC24A"), // Campo
    };

    private static Color? CorDoAmbiente(DadosCena cena)
    {
        if (!string.IsNullOrEmpty(cena.ambiente))
        {
            int p = Array.FindIndex(CenasFixas.Procedurais, f => f.cena == cena.ambiente);
            return p >= 0 ? CoresProcedurais[p % CoresProcedurais.Length] : (Color?)null;
        }
        int i = Array.FindIndex(CenasFixas.Todas, f => f.cena == cena.cenaBase);
        return i >= 0 ? CoresCenasFixas[i % CoresCenasFixas.Length] : (Color?)null;
    }

    private Canvas canvasProprio;
    private Transform raizModais;
    private GameObject painel;
    private RectTransform conteudo;

    /// <summary>Usado pelo GeradorMenus ao montar a cena.</summary>
    public void Configurar(RectTransform areaLista, Sprite sprite, string tituloLista)
    {
        area = areaLista;
        spriteArredondado = sprite;
        titulo = tituloLista;
    }

    // ------------------------------------------------------------------ ciclo de vida

    private void Awake()
    {
        if (spriteArredondado != null) UIFabrica.SpriteArredondado = spriteArredondado;

        // Entrar numa cena (fixa ou personalizada) passa pelo mesmo caminho dos antigos cartões.
        if (aoCarregarCena != null && aoCarregarCena.GetPersistentEventCount() > 0)
            SessaoCena.CarregarCenaUnity = CarregarPeloMenu;
    }

    private void CarregarPeloMenu(string cena)
    {
        if (this != null) aoCarregarCena.Invoke(cena);
        else SessaoCena.CarregadorPadrao(cena);
    }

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
        if (SessaoCena.CarregarCenaUnity == new Action<string>(CarregarPeloMenu))
            SessaoCena.CarregarCenaUnity = SessaoCena.CarregadorPadrao;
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

        RectTransform caixa;
        if (area == null)
        {
            canvasProprio = UIFabrica.CriarCanvas("MenuCenasUI", ordemCanvas);
            raizModais = canvasProprio.transform;

            var fundo = UIFabrica.CriarImagem(canvasProprio.transform, UIFabrica.CorSombra, "MenuCenas");
            UIFabrica.Esticar(fundo.rectTransform);
            painel = fundo.gameObject;

            var img = UIFabrica.CriarImagem(fundo.transform, UIFabrica.CorPainel, "Caixa");
            UIFabrica.Arredondar(img, 0.2f);
            caixa = img.rectTransform;
            caixa.anchorMin = caixa.anchorMax = caixa.pivot = new Vector2(0.5f, 0.5f);
            caixa.sizeDelta = new Vector2(1400, 940);
        }
        else
        {
            // Modais vão para o canvas raiz, por cima do menu (o balão da câmera já foi respondido
            // quando alguém consegue clicar na lista).
            var canvasPai = area.GetComponentInParent<Canvas>();
            raizModais = canvasPai != null ? canvasPai.rootCanvas.transform : area;

            caixa = UIFabrica.CriarRect("MenuCenas", area);
            UIFabrica.Esticar(caixa);
            painel = caixa.gameObject;
        }

        var v = caixa.gameObject.AddComponent<VerticalLayoutGroup>();
        int pad = area == null ? 28 : 0;
        v.padding = new RectOffset(pad, pad, pad, pad);
        v.spacing = 12;
        v.childControlWidth = v.childControlHeight = true;
        v.childForceExpandWidth = true;
        v.childForceExpandHeight = false;

        if (!string.IsNullOrEmpty(titulo))
        {
            var t = UIFabrica.CriarTexto(caixa, titulo, 40, UIFabrica.CorTexto, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            UIFabrica.Layout(t, altura: 56);
        }

        var lista = UIFabrica.CriarLista(caixa, out conteudo, 10);
        UIFabrica.Layout(lista, flexAltura: 1);
    }

    // ------------------------------------------------------------------ lista

    public void Atualizar()
    {
        if (conteudo == null) return;
        UIFabrica.Limpar(conteudo);

        UIFabrica.CriarSecao(conteudo, "Cenas do jogo");
        for (int i = 0; i < CenasFixas.Todas.Length; i++)
            LinhaFixa(CenasFixas.Todas[i], CoresCenasFixas[i % CoresCenasFixas.Length], i + 1);

        List<DadosCena> cenas;
        try { cenas = RepositorioCenas.Listar(); }
        catch (Exception e)
        {
            UIFabrica.CriarSecao(conteudo, "Minhas cenas");
            Texto("Erro ao ler as cenas: " + e.Message);
            return;
        }

        // Cabeçalho "Minhas cenas" com o botão Criar Cena ao lado
        var cab = UIFabrica.CriarLinha(conteudo, 12, 64);
        var secao = UIFabrica.CriarSecao(cab, $"Minhas cenas ({cenas.Count})");
        UIFabrica.Layout(secao, 100, 58, 1);
        UIFabrica.CriarBotao(cab, "+  Criar Cena", AbrirDialogoCriar, UIFabrica.CorDestaque, 240, 56, 24);

        if (cenas.Count == 0)
            Texto("Nenhuma cena criada ainda. Usar \"Criar Cena\" para montar uma com modelos .glb próprios.");
        else
            foreach (var c in cenas) LinhaPersonalizada(c);
    }

    private void Texto(string texto)
    {
        var t = UIFabrica.CriarTexto(conteudo, texto, 22, UIFabrica.CorTextoSuave);
        t.textWrappingMode = TextWrappingModes.Normal;
        UIFabrica.Layout(t, altura: 60);
    }

    private RectTransform NovaLinha(string nome, string detalhe, Color? corMarca, string marca)
    {
        var fundo = UIFabrica.CriarImagem(conteudo, UIFabrica.CorLinha, "Item");
        UIFabrica.Arredondar(fundo, 0.25f);
        var h = fundo.gameObject.AddComponent<HorizontalLayoutGroup>();
        h.padding = new RectOffset(16, 14, 10, 10);
        h.spacing = 14;
        h.childAlignment = TextAnchor.MiddleLeft;
        h.childControlWidth = h.childControlHeight = true;
        h.childForceExpandWidth = h.childForceExpandHeight = false;
        UIFabrica.Layout(fundo, altura: 86);

        // Marca colorida à esquerda (número da cena fixa, ou inicial da personalizada)
        var circulo = UIFabrica.CriarImagem(fundo.transform, corMarca ?? UIFabrica.CorBotao, "Marca");
        UIFabrica.Arredondar(circulo, 0.12f);
        circulo.raycastTarget = false;
        UIFabrica.Layout(circulo, 60, 60);
        var letra = UIFabrica.CriarTexto(circulo.transform, marca, 30,
            UIFabrica.CorTextoPara(corMarca ?? UIFabrica.CorBotao), TextAlignmentOptions.Center, FontStyles.Bold);
        UIFabrica.Esticar(letra.rectTransform);

        var coluna = UIFabrica.CriarColuna(fundo.transform, 2);
        UIFabrica.Layout(coluna, 200, 66, 1);
        var n = UIFabrica.CriarTexto(coluna, nome, 28, UIFabrica.CorTexto, TextAlignmentOptions.BottomLeft, FontStyles.Bold);
        UIFabrica.Layout(n, altura: 36);
        var d = UIFabrica.CriarTexto(coluna, detalhe, 20, UIFabrica.CorTextoSuave, TextAlignmentOptions.TopLeft);
        UIFabrica.Layout(d, altura: 28);

        return (RectTransform)fundo.transform;
    }

    private void LinhaFixa(CenasFixas.Info info, Color cor, int numero)
    {
        var linha = NovaLinha(info.titulo, info.descricao, cor, numero.ToString());
        UIFabrica.CriarBotao(linha, "Entrar", () => SessaoCena.AbrirFixa(info.cena), UIFabrica.CorVerde, 150, 58, 24);
    }

    private void LinhaPersonalizada(DadosCena cena)
    {
        bool baseOk = SessaoCena.CenaBaseDisponivel(cena.cenaBase);
        int animais = cena.ContarAnimais();

        string detalhe = $"{CenasFixas.TituloAmbiente(cena)}  ·  {animais} animal(is)  ·  editada em {cena.DataModificacao:dd/MM/yyyy HH:mm}";
        if (!baseOk) detalhe += "  ·  <color=#F3A48E>ambiente não encontrado</color>";

        string inicial = string.IsNullOrEmpty(cena.nome) ? "?" : cena.nome.Substring(0, 1).ToUpperInvariant();
        Color? cor = CorDoAmbiente(cena);

        var linha = NovaLinha(cena.nome, detalhe, cor, inicial);

        var jogar = UIFabrica.CriarBotao(linha, "Entrar", () => Jogar(cena), UIFabrica.CorVerde, 130, 58);
        var editar = UIFabrica.CriarBotao(linha, "Editar", () => SessaoCena.Editar(cena), UIFabrica.CorAzul, 120, 58);
        jogar.interactable = editar.interactable = baseOk;

        UIFabrica.CriarBotao(linha, "Renomear", () => Renomear(cena), null, -1, 58, 22);
        UIFabrica.CriarBotao(linha, "Duplicar", () => Duplicar(cena), null, -1, 58, 22);
        UIFabrica.CriarBotao(linha, "Apagar", () => Apagar(cena), UIFabrica.CorPerigo, -1, 58, 22);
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

        UIFabrica.CriarSecao(corpo, "Nome");
        var campo = UIFabrica.CriarInput(corpo, "Nome da cena", RepositorioCenas.SugerirNome(), RepositorioCenas.TamanhoMaximoNome);

        UIFabrica.CriarSecao(corpo, "Ambiente");

        // (cena Unity, ambiente procedural) de cada opção
        var opcoes = new List<(string titulo, string cena, string ambiente, Color cor)>();
        for (int i = 0; i < CenasFixas.Todas.Length; i++)
            opcoes.Add((CenasFixas.Todas[i].titulo, CenasFixas.Todas[i].cena, "", CoresCenasFixas[i % CoresCenasFixas.Length]));
        for (int i = 0; i < CenasFixas.Procedurais.Length; i++)
            opcoes.Add((CenasFixas.Procedurais[i].titulo, CenasFixas.CenaHospedeira, CenasFixas.Procedurais[i].cena,
                        CoresProcedurais[i % CoresProcedurais.Length]));

        int escolhida = 0;
        var botoes = new List<Button>();
        TextMeshProUGUI dica = null; // criada depois dos botões, mas já usada por Pintar()
        var linhaBase = UIFabrica.CriarLinha(corpo, 10, 62);
        for (int i = 0; i < opcoes.Count; i++)
        {
            int indice = i;
            var b = UIFabrica.CriarBotao(linhaBase, opcoes[i].titulo, null, null, 0, 60, 22);
            UIFabrica.Layout(b, 0, -1, 1);
            b.onClick.AddListener(() => { escolhida = indice; Pintar(); });
            botoes.Add(b);
        }
        dica = UIFabrica.CriarTexto(corpo, "", 20, UIFabrica.CorTextoSuave);
        UIFabrica.Layout(dica, altura: 28);
        Pintar();

        var rodape = UIFabrica.CriarRodape(corpo);
        UIFabrica.CriarBotao(rodape, "Cancelar", () => Destroy(modal), null, -1, 60);
        UIFabrica.CriarBotao(rodape, "Criar e editar", Criar, UIFabrica.CorDestaque, -1, 60);
        campo.onSubmit.AddListener(_ => Criar());

        void Pintar()
        {
            for (int i = 0; i < botoes.Count; i++)
                UIFabrica.DefinirCor(botoes[i], i == escolhida ? opcoes[i].cor : UIFabrica.CorBotao);
            if (dica == null) return;
            var o = opcoes[escolhida];
            dica.text = string.IsNullOrEmpty(o.ambiente)
                ? "Cenário original do jogo. Os bichos podem ganhar pedra, toco ou ninho para se apoiar."
                : "Ambiente novo: os bichos ficam encaixados em tocas, buracos ou galhos.";
        }

        void Criar()
        {
            if (modal == null) return;
            var o = opcoes[escolhida];
            if (!SessaoCena.CenaBaseDisponivel(o.cena))
            {
                UIFabrica.Mensagem(raizModais, "Ambiente indisponível",
                    $"A cena '{o.cena}' não está na lista de cenas da build (Build Profiles).");
                return;
            }

            DadosCena nova = null;
            if (!Executar(() => nova = RepositorioCenas.Criar(campo.text, o.cena, o.ambiente))) return;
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
