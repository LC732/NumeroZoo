using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;

/// <summary>
/// Monta interface uGUI + TextMeshPro por código, para o menu de cenas e o editor
/// não dependerem de prefabs ligados no Inspector.
/// Usa a fonte padrão do TMP (TMP Settings), a mesma do resto do jogo.
/// </summary>
public static class UIFabrica
{
    // ------------------------------------------------------------------ tema

    public static readonly Color CorSombra = new Color(0f, 0f, 0f, 0.65f);
    public static readonly Color CorPainel = new Color(0.11f, 0.13f, 0.18f, 0.97f);
    public static readonly Color CorLinha = new Color(0.17f, 0.20f, 0.27f, 1f);
    public static readonly Color CorBotao = new Color(0.25f, 0.29f, 0.38f, 1f);
    public static readonly Color CorDestaque = new Color(0.18f, 0.62f, 0.36f, 1f);
    public static readonly Color CorAzul = new Color(0.19f, 0.47f, 0.80f, 1f);
    public static readonly Color CorPerigo = new Color(0.78f, 0.25f, 0.25f, 1f);
    public static readonly Color CorTexto = Color.white;
    public static readonly Color CorTextoSuave = new Color(0.74f, 0.79f, 0.86f, 1f);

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

    public static RectTransform Espacador(Transform pai, float flex = 1)
    {
        var rt = CriarRect("Espaco", pai);
        Layout(rt, flexLargura: flex, flexAltura: 0);
        return rt;
    }

    /// <summary>Lista com rolagem vertical. Retorna o objeto da lista; "conteudo" recebe os itens.</summary>
    public static RectTransform CriarLista(Transform pai, out RectTransform conteudo, float espaco = 8)
    {
        var lista = CriarRect("Lista", pai);
        var fundo = lista.gameObject.AddComponent<Image>();
        fundo.color = new Color(0, 0, 0, 0.15f);
        var scroll = lista.gameObject.AddComponent<ScrollRect>();

        var viewport = CriarRect("Viewport", lista);
        Esticar(viewport, 4);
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
        v.padding = new RectOffset(6, 6, 6, 6);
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

    public static Button CriarBotao(Transform pai, string texto, Action aoClicar, Color? cor = null,
                                    float largura = -1, float altura = 56, float tamanhoFonte = 24)
    {
        var img = CriarImagem(pai, cor ?? CorBotao, "Botao_" + texto);
        var botao = img.gameObject.AddComponent<Button>();
        botao.targetGraphic = img;

        var cores = botao.colors;
        cores.highlightedColor = new Color(1.15f, 1.15f, 1.15f, 1f);
        cores.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
        cores.disabledColor = new Color(0.5f, 0.5f, 0.5f, 0.5f);
        botao.colors = cores;

        var t = CriarTexto(img.transform, texto, tamanhoFonte, CorTexto, TextAlignmentOptions.Center);
        Esticar(t.rectTransform, 6);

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

    public static void DefinirCor(Button botao, Color cor)
    {
        if (botao.targetGraphic != null) botao.targetGraphic.color = cor;
    }

    public static TMP_InputField CriarInput(Transform pai, string placeholder, string valor = "",
                                            int limite = 0, float altura = 56)
    {
        var raiz = CriarRect("Campo", pai);
        raiz.gameObject.SetActive(false); // configura tudo antes do OnEnable do TMP_InputField

        var fundo = raiz.gameObject.AddComponent<Image>();
        fundo.color = new Color(0.06f, 0.07f, 0.10f, 1f);
        Layout(raiz, altura: altura, flexLargura: 1);

        var area = CriarRect("Area", raiz);
        Esticar(area, 0);
        area.offsetMin = new Vector2(14, 6);
        area.offsetMax = new Vector2(-14, -6);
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
        var rt = painel.rectTransform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(largura, 0);

        var v = painel.gameObject.AddComponent<VerticalLayoutGroup>();
        v.padding = new RectOffset(32, 32, 28, 28);
        v.spacing = 18;
        v.childControlWidth = true;
        v.childControlHeight = true;
        v.childForceExpandWidth = true;
        v.childForceExpandHeight = false;
        var fitter = painel.gameObject.AddComponent<ContentSizeFitter>();
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        var t = CriarTexto(painel.transform, titulo, 34, CorTexto, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
        Layout(t, altura: 48);

        corpo = (RectTransform)painel.transform;
        return sombra.gameObject;
    }

    /// <summary>Linha de botões alinhada à direita, para o rodapé dos diálogos.</summary>
    public static RectTransform CriarRodape(Transform corpo)
    {
        var linha = CriarLinha(corpo, 12, 60);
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
        CriarBotao(rodape, "OK", () => Object.Destroy(modal), CorAzul, 140);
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
        CriarBotao(rodape, textoNao, () => { Object.Destroy(modal); aoNao?.Invoke(); });
        CriarBotao(rodape, textoSim, () => { Object.Destroy(modal); aoSim?.Invoke(); }, corSim ?? CorDestaque);
    }

    /// <summary>Pede um texto ao usuário (usado em Renomear).</summary>
    public static void PedirTexto(Transform canvas, string titulo, string placeholder, string valor,
                                  string textoOk, Action<string> aoConfirmar, int limite = 40)
    {
        var modal = CriarModal(canvas, titulo, out var corpo, 680);
        var campo = CriarInput(corpo, placeholder, valor, limite);

        var rodape = CriarRodape(corpo);
        CriarBotao(rodape, "Cancelar", () => Object.Destroy(modal));
        CriarBotao(rodape, textoOk, Confirmar, CorDestaque);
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

    /// <summary>Mensagem curta que some sozinha.</summary>
    public static void Aviso(Transform canvas, string mensagem, float segundos = 3f)
    {
        var fundo = CriarImagem(canvas, new Color(0.05f, 0.06f, 0.08f, 0.92f), "Aviso");
        fundo.raycastTarget = false;
        var rt = fundo.rectTransform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
        rt.pivot = new Vector2(0.5f, 0f);
        rt.anchoredPosition = new Vector2(0, 110);

        var t = CriarTexto(fundo.transform, mensagem, 26, CorTexto, TextAlignmentOptions.Center);
        Esticar(t.rectTransform, 14);
        float largura = Mathf.Min(t.GetPreferredValues(mensagem).x + 48, 1500);
        rt.sizeDelta = new Vector2(largura, 62);

        fundo.gameObject.AddComponent<AutoDestruir>().segundos = segundos;
    }
}
