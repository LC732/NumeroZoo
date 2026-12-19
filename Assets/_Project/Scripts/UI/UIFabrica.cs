using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;

/// <summary>
/// Monta interface uGUI + TextMeshPro por código, para o menu de cenas e o editor
/// não dependerem de prefabs ligados no Inspector.
/// Usa a mesma paleta do GeradorMenus (noite no cerrado + ipê amarelo) e a fonte padrão do TMP.
/// </summary>
public static class UIFabrica
{
    // ------------------------------------------------------------------ paleta (igual ao GeradorMenus)

    public static readonly Color CorSombra = new Color(0f, 0f, 0f, 0.55f);
    public static readonly Color CorFundo = Hex("#10201A");
    public static readonly Color CorPainel = Hex("#172821");
    public static readonly Color CorLinha = Hex("#1D3329");     // "cartão"
    public static readonly Color CorBotao = Hex("#2A4337");
    public static readonly Color CorCampo = Hex("#0E1A15");
    public static readonly Color CorDestaque = Hex("#F2B33D");  // ipê amarelo (ação principal)
    public static readonly Color CorVerde = Hex("#8CC63F");
    public static readonly Color CorAzul = Hex("#4FB3D9");
    public static readonly Color CorPerigo = Hex("#3A2622");
    public static readonly Color CorPerigoTexto = Hex("#F3A48E");
    public static readonly Color CorTexto = Hex("#F2F5F0");
    public static readonly Color CorTextoSuave = Hex("#9DB3A6");
    public static readonly Color CorTextoEscuro = Hex("#13221C");

    /// <summary>
    /// Sprite com cantos arredondados (o UISprite da Unity). O MenuCenas preenche isto ao iniciar,
    /// e como é estático vale também para o editor de cena. Sem ele, os cantos ficam retos.
    /// </summary>
    public static Sprite SpriteArredondado;

    /// <summary>Quantos diálogos modais estão abertos (o editor ignora atalhos enquanto houver algum).</summary>
    public static int ModaisAbertos { get; internal set; }

    // ------------------------------------------------------------------ base

    public static Canvas CriarCanvas(string nome, int ordem)
    {
        GarantirEventSystem();

        var go = new GameObject(nome, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        var canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = ordem;

        var scaler = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;
        return canvas;
    }

    public static void GarantirEventSystem()
    {
        if (EventSystem.current != null || Object.FindFirstObjectByType<EventSystem>() != null) return;

        var go = new GameObject("EventSystem", typeof(EventSystem));
#if ENABLE_INPUT_SYSTEM
        go.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
#else
        go.AddComponent<StandaloneInputModule>();
#endif
    }

    public static RectTransform CriarRect(string nome, Transform pai)
    {
        var go = new GameObject(nome, typeof(RectTransform));
        go.layer = 5; // UI
        var rt = (RectTransform)go.transform;
        rt.SetParent(pai, false);
        return rt;
    }

    public static void Esticar(RectTransform rt, float margem = 0f)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = new Vector2(margem, margem);
        rt.offsetMax = new Vector2(-margem, -margem);
    }

    public static LayoutElement Layout(Component c, float largura = -1, float altura = -1,
                                       float flexLargura = -1, float flexAltura = -1)
    {
        // TryGetComponent: no Editor, GetComponent devolve um "falso null" que quebra o operador ??
        if (!c.TryGetComponent(out LayoutElement le)) le = c.gameObject.AddComponent<LayoutElement>();
        if (largura >= 0) le.preferredWidth = largura;
        if (altura >= 0) { le.preferredHeight = altura; le.minHeight = altura; }
        if (flexLargura >= 0) le.flexibleWidth = flexLargura;
        if (flexAltura >= 0) le.flexibleHeight = flexAltura;
        return le;
    }

    public static Image CriarImagem(Transform pai, Color cor, string nome = "Fundo")
    {
        var rt = CriarRect(nome, pai);
        var img = rt.gameObject.AddComponent<Image>();
        img.color = cor;
        return img;
    }

    /// <summary>Aplica cantos arredondados (menor multiplicador = cantos mais redondos).</summary>
    public static Image Arredondar(Image img, float multiplicador = 0.35f)
    {
        if (SpriteArredondado == null || img == null) return img;
        img.sprite = SpriteArredondado;
        img.type = Image.Type.Sliced;
        img.pixelsPerUnitMultiplier = multiplicador;
        return img;
    }

    public static TextMeshProUGUI CriarTexto(Transform pai, string texto, float tamanho = 26,
                                             Color? cor = null,
                                             TextAlignmentOptions alinhamento = TextAlignmentOptions.MidlineLeft,
                                             FontStyles estilo = FontStyles.Normal)
    {
        var rt = CriarRect("Texto", pai);
        var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
        t.text = texto;
        t.fontSize = tamanho;
        t.color = cor ?? CorTexto;
        t.alignment = alinhamento;
        t.fontStyle = estilo;
        t.raycastTarget = false;
        t.overflowMode = TextOverflowModes.Ellipsis;
        return t;
    }

    /// <summary>Título de seção em amarelo, espaçado (igual ao "ÁUDIO"/"VÍDEO" das configurações).</summary>
    public static TextMeshProUGUI CriarSecao(Transform pai, string texto)
    {
        var t = CriarTexto(pai, texto.ToUpperInvariant(), 18, CorDestaque, TextAlignmentOptions.BottomLeft, FontStyles.Bold);
        t.characterSpacing = 10;
        Layout(t, altura: 30);
        return t;
    }

    public static Image CriarDivisor(Transform pai)
    {
        var d = CriarImagem(pai, CorBotao, "Divisor");
        d.raycastTarget = false;
        Layout(d, altura: 2);
        return d;
    }

    // ------------------------------------------------------------------ layout

    public static RectTransform CriarLinha(Transform pai, float espaco = 10, float altura = -1, int padding = 0,
                                           TextAnchor alinhamento = TextAnchor.MiddleLeft)
    {
        var rt = CriarRect("Linha", pai);
        var h = rt.gameObject.AddComponent<HorizontalLayoutGroup>();
        h.spacing = espaco;
        h.padding = new RectOffset(padding, padding, padding, padding);
        h.childAlignment = alinhamento;
        h.childControlWidth = true;
        h.childControlHeight = true;
        h.childForceExpandWidth = false;
        h.childForceExpandHeight = false;
        if (altura > 0) Layout(rt, altura: altura);
        return rt;
    }

    public static RectTransform CriarColuna(Transform pai, float espaco = 10, int padding = 0)
    {
        var rt = CriarRect("Coluna", pai);
        var v = rt.gameObject.AddComponent<VerticalLayoutGroup>();
        v.spacing = espaco;
        v.padding = new RectOffset(padding, padding, padding, padding);
        v.childAlignment = TextAnchor.UpperLeft;
        v.childControlWidth = true;
        v.childControlHeight = true;
        v.childForceExpandWidth = true;
        v.childForceExpandHeight = false;
        return rt;
    }

    public static RectTransform Espacador(Transform pai, float flexLargura = 0, float flexAltura = 0)
    {
        var rt = CriarRect("Espaco", pai);
        Layout(rt, flexLargura: flexLargura, flexAltura: flexAltura);
        return rt;
    }

    /// <summary>Lista com rolagem vertical. Retorna o objeto da lista; "conteudo" recebe os itens.</summary>
    public static RectTransform CriarLista(Transform pai, out RectTransform conteudo, float espaco = 8)
    {
        var lista = CriarRect("Lista", pai);
        var fundo = lista.gameObject.AddComponent<Image>();
        fundo.color = new Color(0, 0, 0, 0f);
        var scroll = lista.gameObject.AddComponent<ScrollRect>();

        var viewport = CriarRect("Viewport", lista);
        Esticar(viewport);
        viewport.gameObject.AddComponent<RectMask2D>();
        var vpImg = viewport.gameObject.AddComponent<Image>();
        vpImg.color = new Color(0, 0, 0, 0); // necessário para arrastar a lista pelo espaço vazio

        conteudo = CriarRect("Conteudo", viewport);
        conteudo.anchorMin = new Vector2(0, 1);
        conteudo.anchorMax = new Vector2(1, 1);
        conteudo.pivot = new Vector2(0.5f, 1);
        conteudo.sizeDelta = Vector2.zero;
        var v = conteudo.gameObject.AddComponent<VerticalLayoutGroup>();
        v.spacing = espaco;
        v.padding = new RectOffset(2, 2, 2, 2);
        v.childControlWidth = true;
        v.childControlHeight = true;
        v.childForceExpandWidth = true;
        v.childForceExpandHeight = false;
        var fitter = conteudo.gameObject.AddComponent<ContentSizeFitter>();
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        scroll.content = conteudo;
        scroll.viewport = viewport;
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 25f;
        return lista;
    }

    public static void Limpar(Transform t)
    {
        for (int i = t.childCount - 1; i >= 0; i--)
            Object.Destroy(t.GetChild(i).gameObject);
    }

    // ------------------------------------------------------------------ controles

    /// <summary>Cor de texto legível sobre o fundo (escuro em botões claros, como no menu gerado).</summary>
    public static Color CorTextoPara(Color fundo)
    {
        if (fundo == CorPerigo) return CorPerigoTexto;
        float luminancia = 0.2126f * fundo.r + 0.7152f * fundo.g + 0.0722f * fundo.b;
        return luminancia > 0.45f ? CorTextoEscuro : CorTexto;
    }

    public static Button CriarBotao(Transform pai, string texto, Action aoClicar, Color? cor = null,
                                    float largura = -1, float altura = 56, float tamanhoFonte = 24)
    {
        // Imagem branca: a cor real vem do ColorBlock (permite clarear no hover)
        var img = CriarImagem(pai, Color.white, "Botao_" + texto);
        Arredondar(img, 0.35f);
        var botao = img.gameObject.AddComponent<Button>();
        botao.targetGraphic = img;

        var nav = botao.navigation;
        nav.mode = Navigation.Mode.None; // setas/Tab não roubam o foco
        botao.navigation = nav;

        var t = CriarTexto(img.transform, texto, tamanhoFonte, CorTexto, TextAlignmentOptions.Center, FontStyles.Bold);
        Esticar(t.rectTransform, 6);
        DefinirCor(botao, cor ?? CorBotao);

        if (largura < 0) largura = t.GetPreferredValues(texto).x + 36;
        Layout(img, largura, altura);

        if (aoClicar != null) botao.onClick.AddListener(() => aoClicar());
        return botao;
    }

    public static void DefinirTexto(Button botao, string texto)
    {
        var t = botao.GetComponentInChildren<TMP_Text>();
        if (t != null) t.text = texto;
    }

    public static void DefinirCor(Button botao, Color fundo)
    {
        var cores = ColorBlock.defaultColorBlock;
        cores.normalColor = fundo;
        cores.highlightedColor = Color.Lerp(fundo, Color.white, 0.15f);
        cores.pressedColor = Color.Lerp(fundo, Color.black, 0.15f);
        cores.selectedColor = fundo;
        cores.disabledColor = new Color(fundo.r, fundo.g, fundo.b, 0.4f);
        cores.colorMultiplier = 1f;
        cores.fadeDuration = 0.08f;
        botao.colors = cores;

        var t = botao.GetComponentInChildren<TMP_Text>();
        if (t != null) t.color = CorTextoPara(fundo);
    }

    /// <summary>Barra deslizante (mesmo visual do volume nas configurações).</summary>
    public static Slider CriarSlider(Transform pai, float min, float max, float valor, Action<float> aoMudar,
                                     bool inteiros = true, float altura = 36)
    {
        var raiz = CriarRect("Barra", pai);
        Layout(raiz, 0, altura, 1);

        var fundo = CriarImagem(raiz, CorCampo, "Fundo");
        Arredondar(fundo, 0.5f);
        var rtFundo = fundo.rectTransform;
        rtFundo.anchorMin = new Vector2(0, 0.5f);
        rtFundo.anchorMax = new Vector2(1, 0.5f);
        rtFundo.sizeDelta = new Vector2(0, 10);

        var areaPreench = CriarRect("AreaPreenchimento", raiz);
        areaPreench.anchorMin = new Vector2(0, 0.5f);
        areaPreench.anchorMax = new Vector2(1, 0.5f);
        areaPreench.sizeDelta = new Vector2(-20, 10);
        var preench = CriarImagem(areaPreench, CorDestaque, "Preenchimento");
        Arredondar(preench, 0.5f);
        preench.raycastTarget = false;
        preench.rectTransform.sizeDelta = new Vector2(10, 0);

        var areaAlca = CriarRect("AreaAlca", raiz);
        Esticar(areaAlca);
        areaAlca.offsetMin = new Vector2(10, 0);
        areaAlca.offsetMax = new Vector2(-10, 0);
        var alca = CriarImagem(areaAlca, CorTexto, "Alca");
        Arredondar(alca, 0.15f);
        alca.rectTransform.sizeDelta = new Vector2(22, 0);

        var slider = raiz.gameObject.AddComponent<Slider>();
        slider.fillRect = preench.rectTransform;
        slider.handleRect = alca.rectTransform;
        slider.targetGraphic = alca;
        slider.direction = Slider.Direction.LeftToRight;
        slider.minValue = min;
        slider.maxValue = max;
        slider.wholeNumbers = inteiros;
        slider.SetValueWithoutNotify(valor);

        var nav = slider.navigation;
        nav.mode = Navigation.Mode.None;
        slider.navigation = nav;

        if (aoMudar != null) slider.onValueChanged.AddListener(v => aoMudar(v));
        return slider;
    }

    public static TMP_InputField CriarInput(Transform pai, string placeholder, string valor = "",
                                            int limite = 0, float altura = 56)
    {
        var raiz = CriarRect("Campo", pai);
        raiz.gameObject.SetActive(false); // configura tudo antes do OnEnable do TMP_InputField

        var fundo = raiz.gameObject.AddComponent<Image>();
        fundo.color = CorCampo;
        Arredondar(fundo, 0.5f);
        Layout(raiz, altura: altura, flexLargura: 1);

        var area = CriarRect("Area", raiz);
        Esticar(area);
        area.offsetMin = new Vector2(16, 6);
        area.offsetMax = new Vector2(-16, -6);
        area.gameObject.AddComponent<RectMask2D>();

        var dica = CriarTexto(area, placeholder, 24, new Color(1, 1, 1, 0.35f), TextAlignmentOptions.MidlineLeft, FontStyles.Italic);
        Esticar(dica.rectTransform);

        var texto = CriarTexto(area, "", 24, CorTexto, TextAlignmentOptions.MidlineLeft);
        Esticar(texto.rectTransform);
        texto.textWrappingMode = TextWrappingModes.NoWrap;
        texto.overflowMode = TextOverflowModes.Overflow;

        var campo = raiz.gameObject.AddComponent<TMP_InputField>();
        campo.targetGraphic = fundo;
        campo.textViewport = area;
        campo.textComponent = texto;
        campo.placeholder = dica;
        campo.pointSize = 24;
        campo.characterLimit = limite;
        campo.lineType = TMP_InputField.LineType.SingleLine;
        campo.caretColor = CorDestaque;
        campo.selectionColor = new Color(CorDestaque.r, CorDestaque.g, CorDestaque.b, 0.35f);

        raiz.gameObject.SetActive(true);
        campo.text = valor;
        return campo;
    }

    // ------------------------------------------------------------------ diálogos

    /// <summary>
    /// Fundo escurecido que bloqueia cliques + painel central com coluna vertical.
    /// Fechar = Object.Destroy(retorno).
    /// </summary>
    public static GameObject CriarModal(Transform canvas, string titulo, out RectTransform corpo, float largura = 760)
    {
        var sombra = CriarImagem(canvas, CorSombra, "Modal");
        Esticar(sombra.rectTransform);
        sombra.raycastTarget = true;
        sombra.gameObject.AddComponent<MarcadorModal>();

        var painel = CriarImagem(sombra.transform, CorPainel, "Painel");
        Arredondar(painel, 0.2f);
        var rt = painel.rectTransform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(largura, 0);

        var v = painel.gameObject.AddComponent<VerticalLayoutGroup>();
        v.padding = new RectOffset(40, 40, 32, 34);
        v.spacing = 16;
        v.childControlWidth = true;
        v.childControlHeight = true;
        v.childForceExpandWidth = true;
        v.childForceExpandHeight = false;
        var fitter = painel.gameObject.AddComponent<ContentSizeFitter>();
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        var t = CriarTexto(painel.transform, titulo, 36, CorTexto, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
        Layout(t, altura: 52);
        CriarDivisor(painel.transform);

        corpo = (RectTransform)painel.transform;
        return sombra.gameObject;
    }

    /// <summary>Linha de botões alinhada à direita, para o rodapé dos diálogos.</summary>
    public static RectTransform CriarRodape(Transform corpo)
    {
        var linha = CriarLinha(corpo, 14, 62);
        linha.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleRight;
        return linha;
    }

    public static void Mensagem(Transform canvas, string titulo, string mensagem)
    {
        var modal = CriarModal(canvas, titulo, out var corpo, 680);
        var t = CriarTexto(corpo, mensagem, 26, CorTextoSuave);
        t.textWrappingMode = TextWrappingModes.Normal;
        t.overflowMode = TextOverflowModes.Overflow;
        var rodape = CriarRodape(corpo);
        CriarBotao(rodape, "OK", () => Object.Destroy(modal), CorDestaque, 140, 60);
    }

    public static void Confirmar(Transform canvas, string titulo, string mensagem,
                                 string textoSim, Action aoSim, Color? corSim = null,
                                 string textoNao = "Cancelar", Action aoNao = null)
    {
        var modal = CriarModal(canvas, titulo, out var corpo, 680);
        var t = CriarTexto(corpo, mensagem, 26, CorTextoSuave);
        t.textWrappingMode = TextWrappingModes.Normal;
        t.overflowMode = TextOverflowModes.Overflow;

        var rodape = CriarRodape(corpo);
        CriarBotao(rodape, textoNao, () => { Object.Destroy(modal); aoNao?.Invoke(); }, null, -1, 60);
        CriarBotao(rodape, textoSim, () => { Object.Destroy(modal); aoSim?.Invoke(); }, corSim ?? CorDestaque, -1, 60);
    }

    /// <summary>Pede um texto ao usuário (usado em Renomear).</summary>
    public static void PedirTexto(Transform canvas, string titulo, string placeholder, string valor,
                                  string textoOk, Action<string> aoConfirmar, int limite = 40)
    {
        var modal = CriarModal(canvas, titulo, out var corpo, 680);
        var campo = CriarInput(corpo, placeholder, valor, limite);

        var rodape = CriarRodape(corpo);
        CriarBotao(rodape, "Cancelar", () => Object.Destroy(modal), null, -1, 60);
        CriarBotao(rodape, textoOk, Confirmar, CorDestaque, -1, 60);
        campo.onSubmit.AddListener(_ => Confirmar());

        campo.Select();
        campo.ActivateInputField();

        void Confirmar()
        {
            if (modal == null) return;
            string texto = campo.text;
            Object.Destroy(modal);
            aoConfirmar?.Invoke(texto);
        }
    }

    public static GameObject Carregando(Transform canvas, string mensagem)
    {
        var sombra = CriarImagem(canvas, CorSombra, "Carregando");
        Esticar(sombra.rectTransform);
        sombra.gameObject.AddComponent<MarcadorModal>();
        var t = CriarTexto(sombra.transform, mensagem, 36, CorTexto, TextAlignmentOptions.Center, FontStyles.Bold);
        Esticar(t.rectTransform);
        return sombra.gameObject;
    }

    /// <summary>Mensagem curta que some sozinha. "posicao" em unidades do canvas, a partir do centro-baixo.</summary>
    public static void Aviso(Transform canvas, string mensagem, float segundos = 3f, Vector2? posicao = null)
    {
        var fundo = CriarImagem(canvas, new Color(0.06f, 0.11f, 0.09f, 0.95f), "Aviso");
        Arredondar(fundo, 0.35f);
        fundo.raycastTarget = false;
        var rt = fundo.rectTransform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
        rt.pivot = new Vector2(0.5f, 0f);
        rt.anchoredPosition = posicao ?? new Vector2(0, 110);

        var t = CriarTexto(fundo.transform, mensagem, 24, CorTexto, TextAlignmentOptions.Center);
        Esticar(t.rectTransform, 14);
        float largura = Mathf.Min(t.GetPreferredValues(mensagem).x + 48, 1300);
        rt.sizeDelta = new Vector2(largura, 60);

        fundo.gameObject.AddComponent<AutoDestruir>().segundos = segundos;
    }

    // ------------------------------------------------------------------ utilidades

    public static Color Hex(string hex)
    {
        ColorUtility.TryParseHtmlString(hex, out var c);
        return c;
    }
}
