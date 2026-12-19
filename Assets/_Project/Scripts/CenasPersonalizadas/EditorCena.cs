using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Editor de cena em tempo de execução (modo 2D). Adicionado pelo MontadorCenaPersonalizada no modo Editar.
///
/// - Barra lateral fixa à direita com todos os controles (nada flutua por cima da cena).
/// - A imagem da câmera do jogo é reduzida para caber ao lado da barra, mantendo exatamente o
///   mesmo enquadramento do jogo ("Prévia: ajustada"). Dá para voltar à tela cheia na barra.
/// - O modelo só se move na tela (a distância da câmera fica fixa), muda de tamanho e gira nos 3 eixos
///   (botões para virar + duas barras para inclinar).
/// - A câmera (silhueta da criança) continua ligada para ajudar a posicionar os bichos.
///
/// - Vários modelos podem ser selecionados de uma vez (Shift/Ctrl + clique, arrastar uma área no
///   vazio, Ctrl+A); tamanho, distância, rotação, tipo, movimento e suporte valem para todos.
/// - "Distância" leva o modelo para a frente/para trás ao longo da linha que sai da câmera,
///   mantendo o tamanho aparente: só muda quem fica na frente de quem.
///
/// Mouse: clique seleciona · arrastar move · rodinha: tamanho · Shift+rodinha: distância · botão direito gira
/// Teclado: Q/E girar · Del apagar · Ctrl+A todos · Ctrl+D duplicar · Ctrl+S salvar
/// </summary>
public class EditorCena : MonoBehaviour
{
    /// <summary>
    /// Chamado quando o editor abre. Se a câmera estiver desligada (ex.: a pessoa clicou
    /// "Agora não" no início), ligar aqui o ServidorPython / a silhueta.
    /// </summary>
    public static Action AoAbrirEditor;

    private const float LarguraBarra = 420f;     // em unidades do canvas (referência 1920x1080)
    private const float FatorEscala = 1.12f;
    private const float FatorDistancia = 0.88f;   // "Frente" multiplica a distância da câmera por isto
    private const float PassoGiro = 15f;
    private const float LimiarArraste = 4f;      // pixels antes de começar a mover
    private const float ProfundidadeSemReferencia = 8f;

    /// <summary>Lugares usados quando a cena-base não tem animais originais (viewport, em volta do centro).</summary>
    private static readonly Vector2[] LugaresPadrao =
    {
        new Vector2(0.12f, 0.80f), new Vector2(0.37f, 0.85f), new Vector2(0.63f, 0.85f), new Vector2(0.88f, 0.80f),
        new Vector2(0.12f, 0.58f), new Vector2(0.88f, 0.58f),
        new Vector2(0.12f, 0.36f), new Vector2(0.88f, 0.36f),
        new Vector2(0.12f, 0.14f), new Vector2(0.88f, 0.14f),
    };

    private MontadorCenaPersonalizada montador;
    private Camera cam;
    private Rect rectOriginalCamera;
    private Rect ultimoRectAplicado = new Rect(-1, -1, -1, -1);
    private RectTransform faixaCima, faixaBaixo;
    private bool previaAjustada = true;

    private Canvas canvas;
    private RectTransform barra;

    /// <summary>Canvas da cena-base (silhueta, botão da câmera, número, ☰) que passam a seguir a prévia.</summary>
    private class CanvasAdaptado
    {
        public Canvas canvas;
        public RenderMode modo;
        public Camera camera;
        public float distancia;
        public CanvasScaler scaler;
        public CanvasScaler.ScaleMode modoScaler;
    }
    private readonly List<CanvasAdaptado> canvasesCena = new List<CanvasAdaptado>();
    private float proximaBuscaCanvas;

    /// <summary>Selecionado principal (o último clicado): é o que o painel mostra.</summary>
    private ModeloInstanciado selecionado;
    /// <summary>Todos os selecionados.</summary>
    private readonly List<ModeloInstanciado> selecao = new List<ModeloInstanciado>();
    private bool alterado;
    private bool ocupado;

    // arraste (todos os selecionados andam o mesmo tanto na tela)
    private bool botaoPressionado, arrastando;
    private Vector2 mouseInicio, mouseAnterior;
    private readonly List<Vector3> telaInicial = new List<Vector3>();

    // seleção por área
    private bool selecionandoArea, somarArea;
    private Vector2 inicioArea;
    private RectTransform retanguloArea;

    // contornos (um por selecionado)
    private readonly List<LineRenderer> contornos = new List<LineRenderer>();
    private Material materialContorno;
    private readonly Vector3[] cantos = new Vector3[16];

    // UI
    private TextMeshProUGUI textoContador, textoNomeSel, textoInfoSel, textoTamanho, textoDistancia;
    private Button botaoPapel, botaoMovimento, botaoAnimacao, botaoSuporte, botaoPrevia;
    private Slider barraVirar, barraInclinaX, barraInclinaZ;
    private TextMeshProUGUI textoVirar, textoInclinaX, textoInclinaZ;
    private CanvasGroup grupoSelecao;

    // ------------------------------------------------------------------ início / fim

    public void Iniciar(MontadorCenaPersonalizada dono, int falhasAoCarregar)
    {
        montador = dono;
        cam = Camera.main != null ? Camera.main : FindFirstObjectByType<Camera>();
        if (cam != null) rectOriginalCamera = cam.rect;

        try { AoAbrirEditor?.Invoke(); }
        catch (Exception e) { Debug.LogException(e); }

        CriarInterface();
        AdaptarCanvasesDaCena();
        AtualizarContador();
        DefinirSelecao(null);

        if (falhasAoCarregar > 0)
        {
            UIFabrica.Mensagem(canvas.transform, "Modelos não encontrados",
                $"{falhasAoCarregar} modelo(s) desta cena não puderam ser carregados e serão " +
                "removidos quando a cena for salva.");
        }
        else if (montador.Objetos.Count == 0)
        {
            Aviso("Cena vazia: usar \"+ Adicionar animal\" para importar um arquivo .glb.", 5f);
        }
    }

    private void OnDestroy()
    {
        RestaurarCanvasesDaCena();
        if (cam != null) cam.rect = rectOriginalCamera;
        if (canvas != null) Destroy(canvas.gameObject);
        foreach (var lr in contornos) if (lr != null) Destroy(lr.gameObject);
        if (materialContorno != null) Destroy(materialContorno);
    }

    // ------------------------------------------------------------------ loop

    private void Update()
    {
        if (montador == null || canvas == null) return;
        if (cam == null)
        {
            cam = Camera.main != null ? Camera.main : FindFirstObjectByType<Camera>();
            if (cam != null) rectOriginalCamera = cam.rect;
        }

        AjustarPrevia();
        AtualizarCanvasesDaCena();
        AtualizarContorno();

        Vector2 mouse = EntradaEditor.PosicaoMouse;
        bool bloqueado = ocupado || UIFabrica.ModaisAbertos > 0 || cam == null;
        if (bloqueado)
        {
            botaoPressionado = arrastando = false;
            mouseAnterior = mouse;
            return;
        }

        bool sobreUI = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
        bool naCena = cam.pixelRect.Contains(mouse) && !sobreUI;

        selecao.RemoveAll(o => o == null);

        // --- clique / arraste / seleção por área
        if (EntradaEditor.EsquerdoApertou && naCena)
            AoPressionar(mouse);

        if (selecionandoArea)
        {
            if (EntradaEditor.EsquerdoSegurando) DesenharArea(mouse);
            else FinalizarArea(mouse);
        }
        else if (botaoPressionado)
        {
            if (!EntradaEditor.EsquerdoSegurando)
                botaoPressionado = arrastando = false;
            else
            {
                if (!arrastando && (mouse - mouseInicio).sqrMagnitude > LimiarArraste * LimiarArraste)
                    arrastando = true;
                if (arrastando) Arrastar(mouse);
            }
        }

        // --- atalhos da seleção
        if (selecao.Count > 0)
        {
            if (EntradaEditor.DireitoSegurando && naCena && !arrastando)
            {
                float dx = mouse.x - mouseAnterior.x;
                if (Mathf.Abs(dx) > 0.01f) Girar(dx * 0.4f);
            }

            float rolagem = EntradaEditor.Rolagem;
            if (rolagem != 0f && naCena)
            {
                if (EntradaEditor.Shift) Aproximar(rolagem > 0 ? FatorDistancia : 1f / FatorDistancia);
                else Escalar(rolagem > 0 ? FatorEscala : 1f / FatorEscala);
            }

            if (EntradaEditor.Apertou(EntradaEditor.Tecla.Q)) Girar(-PassoGiro);
            if (EntradaEditor.Apertou(EntradaEditor.Tecla.E)) Girar(PassoGiro);
            if (EntradaEditor.Apertou(EntradaEditor.Tecla.Delete)) ApagarSelecionados();
            if (EntradaEditor.Ctrl && EntradaEditor.Apertou(EntradaEditor.Tecla.D)) Duplicar();
        }

        if (EntradaEditor.Ctrl && EntradaEditor.Apertou(EntradaEditor.Tecla.A)) SelecionarTodos();
        if (EntradaEditor.Ctrl && EntradaEditor.Apertou(EntradaEditor.Tecla.S)) Salvar(false);

        mouseAnterior = mouse;
    }

    // ------------------------------------------------------------------ prévia ao lado da barra

    /// <summary>
    /// Encolhe a câmera para a área livre à esquerda da barra, mantendo a proporção da tela.
    /// Assim o enquadramento é idêntico ao do jogo e nada fica escondido atrás da barra.
    /// </summary>
    private void AjustarPrevia()
    {
        if (cam == null || barra == null) return;

        Rect alvo = rectOriginalCamera;
        float livre = 1f;
        if (previaAjustada)
        {
            float larguraBarraPx = LarguraBarra * canvas.scaleFactor;
            livre = Mathf.Clamp01(1f - larguraBarraPx / Mathf.Max(1, Screen.width));
            alvo = new Rect(0f, (1f - livre) * 0.5f, livre, livre);
        }

        // Trocar o rect da câmera a cada frame pode fazer o URP refazer buffers: só quando muda.
        if (alvo == ultimoRectAplicado) return;
        ultimoRectAplicado = alvo;
        cam.rect = alvo;

        // Faixas acima/abaixo da prévia: imagens da UI (bem mais baratas que uma segunda câmera).
        float alturaFaixa = previaAjustada ? (1f - livre) * 0.5f * ((RectTransform)canvas.transform).rect.height : 0f;
        faixaCima.gameObject.SetActive(alturaFaixa > 0.5f);
        faixaBaixo.gameObject.SetActive(alturaFaixa > 0.5f);
        faixaCima.sizeDelta = new Vector2(-LarguraBarra, alturaFaixa);
        faixaBaixo.sizeDelta = new Vector2(-LarguraBarra, alturaFaixa);
    }

    private RectTransform CriarFaixa(string nome, float ancoraY)
    {
        var img = UIFabrica.CriarImagem(canvas.transform, UIFabrica.CorFundo, nome);
        img.raycastTarget = false;
        var rt = img.rectTransform;
        rt.anchorMin = new Vector2(0, ancoraY);
        rt.anchorMax = new Vector2(1, ancoraY);
        rt.pivot = new Vector2(0.5f, ancoraY);
        rt.anchoredPosition = new Vector2(-LarguraBarra * 0.5f, 0);
        rt.SetAsFirstSibling(); // atrás da barra e dos avisos
        return rt;
    }

    private void AlternarPrevia()
    {
        previaAjustada = !previaAjustada;
        ultimoRectAplicado = new Rect(-1, -1, -1, -1);
        AtualizarBotaoPrevia();
    }

    private void AtualizarBotaoPrevia()
    {
        UIFabrica.DefinirTexto(botaoPrevia, previaAjustada ? "Prévia: ajustada à barra" : "Prévia: tela cheia");
    }

    // ------------------------------------------------------------------ UI da cena dentro da prévia

    /// <summary>
    /// Canvas "Screen Space - Overlay" sempre ocupam a tela inteira e ignoram a área da câmera.
    /// Durante a edição eles viram "Screen Space - Camera" presos à câmera do jogo: assim a UI da
    /// cena (silhueta, botão da câmera, número, menu ☰) encolhe junto com a prévia, no lugar certo,
    /// sem ficar atrás da barra lateral. Tudo volta ao normal quando o editor fecha.
    /// </summary>
    private void AdaptarCanvasesDaCena()
    {
        if (cam == null) return;

        foreach (var c in FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (c == null || c == canvas || !c.isRootCanvas) continue;
            if (c.renderMode != RenderMode.ScreenSpaceOverlay) continue; // os de câmera/mundo já acompanham
            if (JaAdaptado(c)) continue;

            var adaptado = new CanvasAdaptado
            {
                canvas = c,
                modo = c.renderMode,
                camera = c.worldCamera,
                distancia = c.planeDistance,
                scaler = c.GetComponent<CanvasScaler>()
            };

            // Mesma ordem de desenho de antes, mas na frente de todo o cenário 3D.
            c.renderMode = RenderMode.ScreenSpaceCamera;
            c.worldCamera = cam;
            c.planeDistance = cam.nearClipPlane + 0.05f;

            if (adaptado.scaler != null)
            {
                adaptado.modoScaler = adaptado.scaler.uiScaleMode;
                // O "Scale With Screen Size" olha a tela inteira; aqui a escala é calculada
                // pelo tamanho da prévia (ver AtualizarCanvasesDaCena).
                if (adaptado.modoScaler == CanvasScaler.ScaleMode.ScaleWithScreenSize)
                    adaptado.scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            }

            canvasesCena.Add(adaptado);
        }
    }

    private bool JaAdaptado(Canvas c)
    {
        for (int i = 0; i < canvasesCena.Count; i++)
            if (canvasesCena[i].canvas == c) return true;
        return false;
    }

    private void AtualizarCanvasesDaCena()
    {
        if (cam == null) return;

        // Canvas criados depois (ex.: prefab de configurações instanciado pela cena)
        if (Time.unscaledTime >= proximaBuscaCanvas)
        {
            proximaBuscaCanvas = Time.unscaledTime + 2f;
            AdaptarCanvasesDaCena();
        }

        Vector2 tamanho = cam.pixelRect.size;
        foreach (var a in canvasesCena)
        {
            if (a.canvas == null) continue;
            if (a.canvas.worldCamera != cam) a.canvas.worldCamera = cam;

            if (a.scaler != null && a.modoScaler == CanvasScaler.ScaleMode.ScaleWithScreenSize)
                a.scaler.scaleFactor = FatorDoScaler(a.scaler, tamanho);
        }
    }

    private void RestaurarCanvasesDaCena()
    {
        foreach (var a in canvasesCena)
        {
            if (a.canvas != null)
            {
                a.canvas.renderMode = a.modo;
                a.canvas.worldCamera = a.camera;
                a.canvas.planeDistance = a.distancia;
            }
            if (a.scaler != null) a.scaler.uiScaleMode = a.modoScaler;
        }
        canvasesCena.Clear();
    }

    /// <summary>Mesma conta do CanvasScaler "Scale With Screen Size", mas para um tamanho qualquer.</summary>
    private static float FatorDoScaler(CanvasScaler s, Vector2 tamanho)
    {
        var r = s.referenceResolution;
        if (r.x <= 0 || r.y <= 0 || tamanho.x <= 0 || tamanho.y <= 0) return 1f;

        switch (s.screenMatchMode)
        {
            case CanvasScaler.ScreenMatchMode.Expand:
                return Mathf.Min(tamanho.x / r.x, tamanho.y / r.y);
            case CanvasScaler.ScreenMatchMode.Shrink:
                return Mathf.Max(tamanho.x / r.x, tamanho.y / r.y);
            default:
                float logL = Mathf.Log(tamanho.x / r.x, 2f);
                float logA = Mathf.Log(tamanho.y / r.y, 2f);
                return Mathf.Pow(2f, Mathf.Lerp(logL, logA, s.matchWidthOrHeight));
        }
    }

    // ------------------------------------------------------------------ seleção e arraste 2D

    private void AoPressionar(Vector2 mouse)
    {
        var alvo = ObjetoSobRaio(cam.ScreenPointToRay(mouse));
        bool somar = EntradaEditor.Shift || EntradaEditor.Ctrl;
        botaoPressionado = arrastando = false;

        if (alvo == null)
        {
            // Clique no vazio: começa a seleção por área (e limpa a seleção, a menos que esteja somando).
            if (!somar) DefinirSelecao(null);
            selecionandoArea = true;
            somarArea = somar;
            inicioArea = mouse;
            return;
        }

        if (somar && selecao.Contains(alvo))
        {
            selecao.Remove(alvo);
            if (selecionado == alvo) selecionado = selecao.Count > 0 ? selecao[selecao.Count - 1] : null;
            AtualizarPainel();
            return;
        }

        if (somar) selecao.Add(alvo);
        else if (!selecao.Contains(alvo)) { selecao.Clear(); selecao.Add(alvo); }
        selecionado = alvo;
        AtualizarPainel();

        // Onde cada selecionado está na tela agora: arrastar move todos do mesmo tanto na tela,
        // cada um na sua própria distância da câmera.
        telaInicial.Clear();
        foreach (var s in selecao) telaInicial.Add(cam.WorldToScreenPoint(s.transform.position));
        mouseInicio = mouse;
        botaoPressionado = true;
    }

    private void Arrastar(Vector2 mouse)
    {
        Vector2 delta = mouse - mouseInicio;
        var r = cam.pixelRect;
        for (int i = 0; i < selecao.Count && i < telaInicial.Count; i++)
        {
            var s = selecao[i];
            if (s == null) continue;
            Vector3 p = telaInicial[i] + (Vector3)delta;
            p.x = Mathf.Clamp(p.x, r.xMin, r.xMax);
            p.y = Mathf.Clamp(p.y, r.yMin, r.yMax);
            MoverParaMundo(s, cam.ScreenToWorldPoint(p));
        }
    }

    private void DesenharArea(Vector2 mouse)
    {
        if ((mouse - inicioArea).sqrMagnitude < LimiarArraste * LimiarArraste)
        {
            retanguloArea.gameObject.SetActive(false);
            return;
        }
        var rtCanvas = (RectTransform)canvas.transform;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(rtCanvas, inicioArea, null, out var a);
        RectTransformUtility.ScreenPointToLocalPointInRectangle(rtCanvas, mouse, null, out var b);
        retanguloArea.anchoredPosition = Vector2.Min(a, b);
        retanguloArea.sizeDelta = new Vector2(Mathf.Abs(a.x - b.x), Mathf.Abs(a.y - b.y));
        retanguloArea.gameObject.SetActive(true);
    }

    private void FinalizarArea(Vector2 mouse)
    {
        selecionandoArea = false;
        retanguloArea.gameObject.SetActive(false);
        if ((mouse - inicioArea).sqrMagnitude < LimiarArraste * LimiarArraste) return;

        var area = Rect.MinMaxRect(Mathf.Min(inicioArea.x, mouse.x), Mathf.Min(inicioArea.y, mouse.y),
                                   Mathf.Max(inicioArea.x, mouse.x), Mathf.Max(inicioArea.y, mouse.y));
        if (!somarArea) selecao.Clear();
        foreach (var o in montador.Objetos)
        {
            if (o == null || selecao.Contains(o)) continue;
            Vector3 tela = cam.WorldToScreenPoint(o.transform.position + Vector3.up * o.AlturaMundo * 0.5f);
            if (tela.z > 0f && area.Contains(tela)) selecao.Add(o);
        }
        selecionado = selecao.Count > 0 ? selecao[selecao.Count - 1] : null;
        AtualizarPainel();
    }

    private void SelecionarTodos()
    {
        var todos = new List<ModeloInstanciado>();
        foreach (var o in montador.Objetos) if (o != null) todos.Add(o);
        DefinirSelecaoVarios(todos);
    }

    private ModeloInstanciado ObjetoSobRaio(Ray raio)
    {
        var acertos = Physics.RaycastAll(raio, 1000f, ~0, QueryTriggerInteraction.Collide);
        Array.Sort(acertos, (a, b) => a.distance.CompareTo(b.distance));
        foreach (var h in acertos)
        {
            var mi = h.collider.GetComponentInParent<ModeloInstanciado>();
            if (mi != null && montador.Objetos.Contains(mi)) return mi;
        }
        return null;
    }

    private void DefinirSelecao(ModeloInstanciado mi)
    {
        selecao.Clear();
        if (mi != null) selecao.Add(mi);
        selecionado = mi;
        AtualizarPainel();
    }

    private void DefinirSelecaoVarios(List<ModeloInstanciado> lista)
    {
        selecao.Clear();
        foreach (var o in lista) if (o != null) selecao.Add(o);
        selecionado = selecao.Count > 0 ? selecao[selecao.Count - 1] : null;
        AtualizarPainel();
    }

    // ------------------------------------------------------------------ transformações

    private void MoverParaMundo(ModeloInstanciado mi, Vector3 posMundo)
    {
        posMundo = montador.AjustarPosicao(mi, posMundo); // encosta no paredão/tronco, se houver
        var pai = mi.transform.parent;
        mi.Mover(pai != null ? pai.InverseTransformPoint(posMundo) : posMundo);
        alterado = true;
    }

    /// <summary>Repete a mesma ação em todos os selecionados.</summary>
    private void ParaCada(Action<ModeloInstanciado> acao)
    {
        if (selecao.Count == 0) return;
        foreach (var s in selecao.ToArray())
            if (s != null) acao(s);
        alterado = true;
        AtualizarValores();
    }

    private void Escalar(float fator) => ParaCada(s =>
    {
        s.Redimensionar(s.Dados.escala * fator);
        if (montador.EncaixaNaSuperficie) MoverParaMundo(s, s.transform.position); // reencaixa
    });

    /// <summary>
    /// fator menor que 1 aproxima da câmera, maior que 1 afasta. O modelo anda na linha que sai
    /// da câmera e passa por ele: continua no mesmo ponto da tela e, como a escala acompanha,
    /// com o mesmo tamanho aparente. Só muda quem fica na frente de quem (e onde o suporte encosta).
    /// Nos ambientes procedurais a superfície define a distância: o bicho só "sai" da toca.
    /// </summary>
    private void Aproximar(float fator) => ParaCada(s =>
    {
        if (montador.EncaixaNaSuperficie)
        {
            float passo = s.AlturaMundo * 0.15f;
            s.Dados.afastamento = Mathf.Max(0f, s.Dados.afastamento + (fator < 1f ? passo : -passo));
            MoverParaMundo(s, s.transform.position);
            return;
        }

        Vector3 origem = cam.transform.position;
        float altura = s.AlturaMundo;
        Vector3 centro = s.transform.position + Vector3.up * altura * 0.5f;
        Vector3 novoCentro = origem + (centro - origem) * fator;
        float novaEscala = s.Dados.escala * fator;

        if (Profundidade(novoCentro) < cam.nearClipPlane + 0.3f) return; // encostaria na câmera
        if (novaEscala < ModeloInstanciado.EscalaMinima || novaEscala > ModeloInstanciado.EscalaMaxima) return;

        Vector3 pivo = novoCentro - Vector3.up * altura * fator * 0.5f;
        var pai = s.transform.parent;
        s.DefinirPose(pai != null ? pai.InverseTransformPoint(pivo) : pivo, s.Rotacao, novaEscala);
    });

    /// <summary>Vira em volta do eixo vertical (bicho olhando para a esquerda/direita).</summary>
    private void Girar(float graus) => ParaCada(s =>
    {
        var r = s.Rotacao;
        r.y += graus;
        s.Rotacionar(r);
    });

    /// <summary>Barra "Virar": ângulo em relação a ficar de frente para a câmera.</summary>
    private void VirarRelativo(float graus) => ParaCada(s =>
    {
        var r = s.Rotacao;
        r.y = YawCamera() + graus;
        s.Rotacionar(r);
    });

    /// <summary>Inclinação pelas barras: eixo 0 = X (frente/trás), eixo 2 = Z (para os lados).</summary>
    private void Inclinar(int eixo, float graus) => ParaCada(s =>
    {
        var r = s.Rotacao;
        r[eixo] = graus;
        s.Rotacionar(r);
    });

    /// <summary>Deixa de frente para a câmera e sem inclinação.</summary>
    private void OlharParaCamera() => ParaCada(s => s.Rotacionar(new Vector3(0f, YawCamera(), 0f)));

    /// <summary>Ângulo de "virar" em relação a ficar de frente para a câmera (0° = olhando para a criança).</summary>
    private float AnguloAtual()
    {
        if (selecionado == null || cam == null) return 0f;
        return Mathf.DeltaAngle(YawCamera(), selecionado.Rotacao.y);
    }

    // ------------------------------------------------------------------ lugares e tamanhos iniciais

    private float ProfundidadeReferencia()
    {
        float soma = 0f;
        int n = 0;
        foreach (var p in montador.PosicoesOriginais) { soma += Profundidade(p); n++; }
        if (n == 0)
            foreach (var o in montador.Objetos)
                if (o != null) { soma += Profundidade(o.transform.position); n++; }

        float media = n > 0 ? soma / n : ProfundidadeSemReferencia;
        return Mathf.Max(media, cam.nearClipPlane + 0.5f);
    }

    private float Profundidade(Vector3 p) => Vector3.Dot(p - cam.transform.position, cam.transform.forward);

    /// <summary>Lugar do animal de número "indice" (0 = primeiro a aparecer).</summary>
    private Vector3 LugarDoAnimal(int indice)
    {
        if (montador.Ambiente != null)
        {
            var lugares = montador.Ambiente.Lugares;
            return montador.Ambiente.PontoNaTela(lugares[indice % lugares.Length]);
        }

        if (indice < montador.PosicoesOriginais.Count)
            return montador.PosicoesOriginais[indice];

        var vp = LugaresPadrao[indice % LugaresPadrao.Length];
        return cam.ViewportToWorldPoint(new Vector3(vp.x, vp.y, ProfundidadeReferencia()));
    }

    /// <summary>Tamanho para o modelo ocupar uns 12% da altura da tela naquele ponto.</summary>
    private float EscalaVisivel(Vector3 posMundo)
    {
        float d = Mathf.Max(Profundidade(posMundo), 0.5f);
        float alturaVisivel = cam.orthographic
            ? cam.orthographicSize * 2f
            : 2f * d * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
        return Mathf.Clamp(alturaVisivel * 0.12f, ModeloInstanciado.EscalaMinima, ModeloInstanciado.EscalaMaxima);
    }

    /// <summary>Ângulo (eixo Y) em que o modelo fica de frente para a câmera.</summary>
    private float YawCamera()
    {
        Vector3 paraCamera = -cam.transform.forward;
        paraCamera.y = 0f;
        return paraCamera.sqrMagnitude < 1e-4f ? 0f : Quaternion.LookRotation(paraCamera).eulerAngles.y;
    }

    // ------------------------------------------------------------------ adicionar / duplicar / apagar

    private void PedirArquivo(PapelObjeto papel)
    {
        if (ocupado) return;

        if (papel == PapelObjeto.Animal && montador.ContarAnimais() >= CenasFixas.MaxAnimais)
        {
            Aviso($"A cena já tem {CenasFixas.MaxAnimais} animais (o máximo).");
            return;
        }

        string titulo = papel == PapelObjeto.Animal ? "Escolher animal (.glb)" : "Escolher decoração (.glb)";
        SeletorArquivo.Escolher(canvas.transform, titulo, ".glb", caminho => _ = ImportarEAdicionar(caminho, papel));
    }

    private async Task ImportarEAdicionar(string caminho, PapelObjeto papel)
    {
        if (ocupado || string.IsNullOrEmpty(caminho)) return;
        ocupado = true;
        var carregando = UIFabrica.Carregando(canvas.transform, "Importando modelo...");

        try
        {
            string arquivo;
            try { arquivo = RepositorioCenas.ImportarModelo(caminho); }
            catch (Exception e)
            {
                UIFabrica.Mensagem(canvas.transform, "Não foi possível importar", e.Message);
                return;
            }

            var modelo = await montador.Importador.CarregarAsync(RepositorioCenas.CaminhoModelo(arquivo));
            if (this == null) return;
            if (modelo == null)
            {
                UIFabrica.Mensagem(canvas.transform, "Arquivo inválido",
                    "O glTFast não conseguiu ler este .glb. Testar exportar o modelo de novo " +
                    "(Blender: File > Export > glTF 2.0, formato glTF Binary).");
                return;
            }

            // Animal: preenche os lugares que faltam até 10. Decoração: uma cópia no centro-baixo.
            int primeiroIndice = montador.ContarAnimais();
            int quantidade = papel == PapelObjeto.Animal
                ? Mathf.Max(1, CenasFixas.MaxAnimais - primeiroIndice)
                : 1;

            var rotacao = new Vector3(0f, YawCamera(), 0f);
            string nome = Path.GetFileNameWithoutExtension(caminho);
            var criados = new List<ModeloInstanciado>();

            for (int i = 0; i < quantidade; i++)
            {
                Vector3 pos = papel == PapelObjeto.Animal
                    ? LugarDoAnimal(primeiroIndice + i)
                    : montador.Ambiente != null
                        ? montador.Ambiente.PontoNaTela(new Vector2(0.5f, 0.15f))
                        : cam.ViewportToWorldPoint(new Vector3(0.5f, 0.15f, ProfundidadeReferencia()));
                var suporte = montador.SuportePadrao;

                var dados = new DadosObjeto
                {
                    id = DadosObjeto.NovoId(),
                    arquivoModelo = arquivo,
                    nomeModelo = nome,
                    papel = papel,
                    // Sem animação própria (e sem suporte), o animal flutua para não parecer "parado demais".
                    movimento = modelo.TemAnimacao || suporte != TipoSuporte.Nenhum ? TipoMovimento.Parado : TipoMovimento.Flutuar,
                    suporte = suporte,
                    animacao = modelo.Animacoes.Length > 0 ? modelo.Animacoes[0] : "",
                    posicao = montador.Raiz.InverseTransformPoint(pos),
                    rotacao = rotacao,
                    escala = EscalaVisivel(pos)
                };

                var mi = await montador.CriarObjeto(dados);
                if (this == null) return;
                if (mi != null && montador.EncaixaNaSuperficie) MoverParaMundo(mi, mi.transform.position); // encosta na superfície
                if (mi != null) criados.Add(mi);
            }

            montador.AtualizarCriaturas();
            alterado = true;
            DefinirSelecaoVarios(criados); // já vêm todas selecionadas, para ajustar o tamanho de uma vez
            AtualizarContador();

            string sobreAnimacao = modelo.TemAnimacao
                ? $"com animação ({modelo.Animacoes.Length} clipe{(modelo.Animacoes.Length > 1 ? "s" : "")})"
                : "sem animação";
            string copias = quantidade > 1 ? $" - {quantidade} cópias criadas" : "";
            if (modelo.Pesado)
                UIFabrica.Mensagem(canvas.transform, "Modelo pesado",
                    $"\"{nome}\" foi importado, mas pode deixar o jogo lento com várias cópias na tela:\n\n" +
                    modelo.AvisoPeso.Replace("; ", "\n") +
                    "\n\nNo Blender dá para reduzir com o modificador Decimate e exportar as texturas em 1024 ou 2048px.");
            else
                Aviso($"\"{nome}\" importado {sobreAnimacao}{copias}.", 4f);
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            if (canvas != null) UIFabrica.Mensagem(canvas.transform, "Erro", e.Message);
        }
        finally
        {
            if (carregando != null) Destroy(carregando);
            ocupado = false;
        }
    }

    private async void Duplicar()
    {
        if (selecao.Count == 0 || ocupado) return;

        int animais = 0;
        foreach (var s in selecao) if (s != null && s.EhAnimal) animais++;
        if (montador.ContarAnimais() + animais > CenasFixas.MaxAnimais)
        {
            Aviso($"Duplicar passaria do limite de {CenasFixas.MaxAnimais} animais.");
            return;
        }

        ocupado = true;
        var copias = new List<ModeloInstanciado>();
        try
        {
            foreach (var s in selecao.ToArray())
            {
                if (s == null) continue;
                s.CopiarTransformParaDados();
                var dados = s.Dados.Clonar();

                // A cópia aparece ao lado, na mesma distância da câmera.
                Vector3 posMundo = s.transform.position + cam.transform.right * (s.Dados.escala * 1.2f);
                dados.posicao = montador.Raiz.InverseTransformPoint(posMundo);

                var novo = await montador.CriarObjeto(dados);
                if (this == null) return;
                if (novo == null) continue;
                if (montador.EncaixaNaSuperficie) MoverParaMundo(novo, novo.transform.position);
                copias.Add(novo);
            }

            montador.AtualizarCriaturas();
            alterado = true;
            DefinirSelecaoVarios(copias);
            AtualizarContador();
        }
        finally { ocupado = false; }
    }

    private void ApagarSelecionados()
    {
        if (selecao.Count == 0) return;
        foreach (var s in selecao.ToArray())
            if (s != null) montador.Remover(s);
        DefinirSelecao(null);
        alterado = true;
        AtualizarContador();
    }

    // ------------------------------------------------------------------ propriedades do selecionado

    private void AlternarPapel()
    {
        if (selecionado == null) return;
        var novo = selecionado.Dados.papel == PapelObjeto.Animal ? PapelObjeto.Decoracao : PapelObjeto.Animal;

        if (novo == PapelObjeto.Animal)
        {
            int viram = 0;
            foreach (var s in selecao) if (s != null && !s.EhAnimal) viram++;
            if (montador.ContarAnimais() + viram > CenasFixas.MaxAnimais)
            {
                Aviso($"Passaria do limite de {CenasFixas.MaxAnimais} animais.");
                return;
            }
        }

        foreach (var s in selecao.ToArray())
        {
            if (s == null || s.Dados.papel == novo) continue;
            s.Dados.papel = novo;
            s.AplicarPapel(montador.ConfigModelos, montador.Particula);
            if (s.Criatura != null) s.Criatura.Pausada = true;
        }

        montador.AtualizarCriaturas();
        alterado = true;
        AtualizarPainel();
        AtualizarContador();
    }

    /// <summary>Passa para o próximo suporte disponível neste ambiente (em todos os selecionados).</summary>
    private void ProximoSuporte()
    {
        if (selecionado == null) return;
        var opcoes = montador.SuportesDisponiveis;
        int i = Array.IndexOf(opcoes, selecionado.Dados.suporte);
        var novo = opcoes[(i + 1) % opcoes.Length];

        foreach (var s in selecao.ToArray())
        {
            if (s == null) continue;
            s.DefinirSuporte(novo);
            if (montador.EncaixaNaSuperficie) MoverParaMundo(s, s.transform.position); // entra/sai do buraco
            // Bicho apoiado não flutua (o suporte ficaria no lugar e ele subindo e descendo)
            if (novo != TipoSuporte.Nenhum && s.Dados.movimento == TipoMovimento.Flutuar)
            {
                s.Dados.movimento = TipoMovimento.Parado;
                s.AplicarMovimento(montador.ConfigModelos);
            }
        }
        alterado = true;
        AtualizarPainel();
    }

    private string NomeSuporte(TipoSuporte t)
    {
        switch (t)
        {
            case TipoSuporte.Pedra: return "Pedra";
            case TipoSuporte.Toco: return "Toco";
            case TipoSuporte.PosteNinho: return "Poste com ninho";
            case TipoSuporte.Buraco: return montador.Ambiente is AmbienteTronco ? "Buraco" : "Toca";
            case TipoSuporte.Galho: return "Galho";
            default: return "Nenhum";
        }
    }

    /// <summary>Alterna entre Parado e Flutuar ("Passear" mudaria a distância da câmera, então fica de fora).</summary>
    private void AlternarMovimento()
    {
        if (selecionado == null || !selecionado.EhAnimal) return;
        var novo = selecionado.Dados.movimento == TipoMovimento.Flutuar ? TipoMovimento.Parado : TipoMovimento.Flutuar;
        foreach (var s in selecao.ToArray())
        {
            if (s == null || !s.EhAnimal) continue;
            s.Dados.movimento = novo;
            s.AplicarMovimento(montador.ConfigModelos);
        }
        alterado = true;
        AtualizarPainel();
    }

    private void ProximaAnimacao()
    {
        if (selecionado == null) return;
        string clipe = selecionado.ProximaAnimacao();
        // As cópias do mesmo modelo ficam com o mesmo clipe
        foreach (var s in selecao)
        {
            if (s == null || s == selecionado || s.Dados.arquivoModelo != selecionado.Dados.arquivoModelo) continue;
            s.Dados.animacao = clipe;
            s.AplicarAnimacao();
        }
        alterado = true;
        AtualizarPainel();
    }

    // ------------------------------------------------------------------ salvar / sair

    private void Salvar(bool sairDepois)
    {
        if (ocupado) return;
        try
        {
            montador.ColetarDados();
            RepositorioCenas.Salvar(montador.Dados);
            RepositorioCenas.LimparModelosOrfaos();
            alterado = false;

            if (sairDepois) { SessaoCena.VoltarAoMenu(); return; }

            int animais = montador.ContarAnimais();
            string extra = animais < CenasFixas.MaxAnimais
                ? $" Atenção: só {animais} animal(is); com mais dedos do que isso, nada novo aparece."
                : "";
            Aviso("Cena salva." + extra, extra.Length > 0 ? 5f : 2.5f);
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            UIFabrica.Mensagem(canvas.transform, "Erro ao salvar", e.Message);
        }
    }

    private void Sair()
    {
        if (ocupado) return;
        if (!alterado) { SessaoCena.VoltarAoMenu(); return; }

        var modal = UIFabrica.CriarModal(canvas.transform, "Sair do editor", out var corpo, 760);
        var t = UIFabrica.CriarTexto(corpo, "Há alterações não salvas nesta cena.", 26, UIFabrica.CorTextoSuave);
        UIFabrica.Layout(t, altura: 40);
        var rodape = UIFabrica.CriarRodape(corpo);
        UIFabrica.CriarBotao(rodape, "Cancelar", () => Destroy(modal), null, -1, 60);
        UIFabrica.CriarBotao(rodape, "Sair sem salvar", () => { Destroy(modal); SessaoCena.VoltarAoMenu(); }, UIFabrica.CorPerigo, -1, 60);
        UIFabrica.CriarBotao(rodape, "Salvar e sair", () => { Destroy(modal); Salvar(true); }, UIFabrica.CorDestaque, -1, 60);
    }

    // ------------------------------------------------------------------ interface (barra lateral)

    private void Aviso(string mensagem, float segundos = 3f)
    {
        // Centralizado na área da cena (à esquerda da barra), perto do rodapé.
        float deslocamento = previaAjustada ? -LarguraBarra * 0.5f : 0f;
        UIFabrica.Aviso(canvas.transform, mensagem, segundos, new Vector2(deslocamento, 40));
    }

    private void CriarInterface()
    {
        canvas = UIFabrica.CriarCanvas("EditorCenaUI", 500);
        faixaCima = CriarFaixa("FaixaCima", 1f);
        faixaBaixo = CriarFaixa("FaixaBaixo", 0f);

        // Retângulo da seleção por área
        var area = UIFabrica.CriarImagem(canvas.transform, new Color(0.95f, 0.70f, 0.24f, 0.16f), "AreaSelecao");
        area.raycastTarget = false;
        var contornoArea = area.gameObject.AddComponent<Outline>();
        contornoArea.effectColor = UIFabrica.CorDestaque;
        contornoArea.effectDistance = new Vector2(2f, -2f);
        retanguloArea = area.rectTransform;
        retanguloArea.anchorMin = retanguloArea.anchorMax = new Vector2(0.5f, 0.5f);
        retanguloArea.pivot = Vector2.zero;
        area.gameObject.SetActive(false);

        var fundoBarra = UIFabrica.CriarImagem(canvas.transform, UIFabrica.CorPainel, "BarraLateral");
        barra = fundoBarra.rectTransform;
        barra.anchorMin = new Vector2(1, 0);
        barra.anchorMax = new Vector2(1, 1);
        barra.pivot = new Vector2(1, 0.5f);
        barra.sizeDelta = new Vector2(LarguraBarra, 0);
        barra.anchoredPosition = Vector2.zero;

        var v = fundoBarra.gameObject.AddComponent<VerticalLayoutGroup>();
        v.padding = new RectOffset(22, 22, 22, 22);
        v.spacing = 8;
        v.childControlWidth = v.childControlHeight = true;
        v.childForceExpandWidth = true;
        v.childForceExpandHeight = false;

        var b = barra.transform;

        // --- cabeçalho
        var titulo = UIFabrica.CriarTexto(b, montador.Dados.nome, 30, UIFabrica.CorTexto, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
        UIFabrica.Layout(titulo, altura: 38);
        var sub = UIFabrica.CriarTexto(b, "Ambiente: " + CenasFixas.TituloAmbiente(montador.Dados), 20, UIFabrica.CorTextoSuave);
        UIFabrica.Layout(sub, altura: 24);
        textoContador = UIFabrica.CriarTexto(b, "", 22, UIFabrica.CorTextoSuave);
        UIFabrica.Layout(textoContador, altura: 28);

        UIFabrica.CriarBotao(b, "+ Adicionar animal", () => PedirArquivo(PapelObjeto.Animal), UIFabrica.CorDestaque, -1, 48);
        UIFabrica.CriarBotao(b, "+ Adicionar decoração", () => PedirArquivo(PapelObjeto.Decoracao), null, -1, 44);

        UIFabrica.Espacador(b, 0, 0).GetComponent<LayoutElement>().preferredHeight = 4;
        UIFabrica.CriarDivisor(b);
        UIFabrica.CriarSecao(b, "Seleção");

        // --- grupo do selecionado (fica sempre no lugar; só desativa quando não há seleção)
        var grupo = UIFabrica.CriarColuna(b, 8);
        grupoSelecao = grupo.gameObject.AddComponent<CanvasGroup>();
        var g = grupo.transform;

        textoNomeSel = UIFabrica.CriarTexto(g, "", 26, UIFabrica.CorTexto, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
        UIFabrica.Layout(textoNomeSel, altura: 32);
        textoInfoSel = UIFabrica.CriarTexto(g, "", 19, UIFabrica.CorTextoSuave);
        textoInfoSel.textWrappingMode = TextWrappingModes.Normal;
        textoInfoSel.overflowMode = TextOverflowModes.Overflow;
        UIFabrica.Layout(textoInfoSel, altura: 56);

        // Tamanho:  [ - ]  Tamanho 1.20  [ + ]
        var linhaTam = UIFabrica.CriarLinha(g, 8, 46);
        UIFabrica.CriarBotao(linhaTam, "-", () => Escalar(1f / FatorEscala), null, 84, 46, 32);
        textoTamanho = UIFabrica.CriarTexto(linhaTam, "", 20, UIFabrica.CorTexto, TextAlignmentOptions.Center);
        UIFabrica.Layout(textoTamanho, 0, 46, 1);
        UIFabrica.CriarBotao(linhaTam, "+", () => Escalar(FatorEscala), null, 84, 46, 32);

        // Distância:  [ Trás ]  Distância 12.3  [ Frente ]  (mantém o tamanho aparente)
        var linhaDist = UIFabrica.CriarLinha(g, 8, 46);
        UIFabrica.CriarBotao(linhaDist, "Trás", () => Aproximar(1f / FatorDistancia), null, 84, 46, 20);
        textoDistancia = UIFabrica.CriarTexto(linhaDist, "", 20, UIFabrica.CorTexto, TextAlignmentOptions.Center);
        UIFabrica.Layout(textoDistancia, 0, 46, 1);
        UIFabrica.CriarBotao(linhaDist, "Frente", () => Aproximar(FatorDistancia), null, 84, 46, 20);

        // Rotação: três barras de -180° a 180°.
        // "Virar" é medido a partir de "de frente para a câmera" (0° = olhando para a criança).
        (barraVirar, textoVirar) = LinhaInclinacao(g, "Virar", VirarRelativo);
        (barraInclinaX, textoInclinaX) = LinhaInclinacao(g, "Frente/trás", v => Inclinar(0, v));
        (barraInclinaZ, textoInclinaZ) = LinhaInclinacao(g, "Lados", v => Inclinar(2, v));

        var linhaTipo = UIFabrica.CriarLinha(g, 8, 40);
        botaoPapel = UIFabrica.CriarBotao(linhaTipo, "Tipo", AlternarPapel, null, -1, 40, 19);
        Expandir(botaoPapel);
        botaoMovimento = UIFabrica.CriarBotao(linhaTipo, "Movimento", AlternarMovimento, null, -1, 40, 19);
        Expandir(botaoMovimento);
        botaoSuporte = UIFabrica.CriarBotao(g, "Suporte", ProximoSuporte, UIFabrica.CorLinha, -1, 40, 19);
        botaoAnimacao = UIFabrica.CriarBotao(g, "Animação", ProximaAnimacao, null, -1, 40, 19);

        var linhaAcoes = UIFabrica.CriarLinha(g, 8, 40);
        Expandir(UIFabrica.CriarBotao(linhaAcoes, "Duplicar", Duplicar, null, -1, 40, 19));
        Expandir(UIFabrica.CriarBotao(linhaAcoes, "De frente", OlharParaCamera, null, -1, 40, 19));
        Expandir(UIFabrica.CriarBotao(linhaAcoes, "Apagar", ApagarSelecionados, UIFabrica.CorPerigo, -1, 40, 19));

        // --- empurra o resto para o rodapé da barra
        UIFabrica.Espacador(b, 0, 1);

        botaoPrevia = UIFabrica.CriarBotao(b, "Prévia", AlternarPrevia, UIFabrica.CorLinha, -1, 44, 20);
        AtualizarBotaoPrevia();

        var ajuda = UIFabrica.CriarTexto(b,
            "Arrastar: mover  ·  Rodinha: tamanho  ·  Shift+rodinha: distância\n" +
            "Shift/Ctrl+clique ou arrastar no vazio: vários  ·  Ctrl+A: todos\n" +
            "Botão direito ou Q/E: virar  ·  Del: apagar  ·  Ctrl+D: duplicar",
            16, UIFabrica.CorTextoSuave, TextAlignmentOptions.TopLeft);
        ajuda.textWrappingMode = TextWrappingModes.Normal;
        ajuda.overflowMode = TextOverflowModes.Overflow;
        UIFabrica.Layout(ajuda, altura: 62);

        var linhaFim = UIFabrica.CriarLinha(b, 10, 54);
        Expandir(UIFabrica.CriarBotao(linhaFim, "Salvar", () => Salvar(false), UIFabrica.CorAzul, -1, 54));
        Expandir(UIFabrica.CriarBotao(linhaFim, "Sair", Sair, null, -1, 54));
    }

    private static void Expandir(Button b) => UIFabrica.Layout(b, 0, -1, 1);

    private (Slider, TextMeshProUGUI) LinhaInclinacao(Transform pai, string rotulo, Action<float> aoMudar)
    {
        var linha = UIFabrica.CriarLinha(pai, 8, 38);
        var t = UIFabrica.CriarTexto(linha, rotulo, 19, UIFabrica.CorTextoSuave);
        UIFabrica.Layout(t, 104, 38);
        var barraSlider = UIFabrica.CriarSlider(linha, -180f, 180f, 0f, aoMudar);
        var valor = UIFabrica.CriarTexto(linha, "0°", 19, UIFabrica.CorTexto, TextAlignmentOptions.MidlineRight);
        UIFabrica.Layout(valor, 56, 38);
        return (barraSlider, valor);
    }

    private void AtualizarContador()
    {
        int n = montador.ContarAnimais();
        textoContador.text = $"Animais: {n}/{CenasFixas.MaxAnimais}";
        textoContador.color = n == CenasFixas.MaxAnimais ? UIFabrica.CorTextoSuave : UIFabrica.CorDestaque;
    }

    private void AtualizarValores()
    {
        if (selecionado == null) return;
        textoTamanho.text = $"Tamanho {selecionado.Dados.escala:0.00}";
        textoDistancia.text = montador.EncaixaNaSuperficie
            ? $"Fora da toca {selecionado.Dados.afastamento:0.00}"
            : $"Distância {Profundidade(selecionado.transform.position + Vector3.up * selecionado.AlturaMundo * 0.5f):0.0}";
        float virar = AnguloAtual();
        barraVirar.SetValueWithoutNotify(Mathf.Round(virar));
        textoVirar.text = $"{Mathf.RoundToInt(virar)}°";

        var r = selecionado.Rotacao;
        barraInclinaX.SetValueWithoutNotify(Mathf.Round(r.x));
        barraInclinaZ.SetValueWithoutNotify(Mathf.Round(r.z));
        textoInclinaX.text = $"{Mathf.RoundToInt(r.x)}°";
        textoInclinaZ.text = $"{Mathf.RoundToInt(r.z)}°";
    }

    private void AtualizarPainel()
    {
        if (grupoSelecao == null) return;

        bool tem = selecionado != null;
        grupoSelecao.interactable = tem;
        grupoSelecao.blocksRaycasts = tem;
        grupoSelecao.alpha = tem ? 1f : 0.35f;

        if (!tem)
        {
            textoNomeSel.text = "Nenhum";
            textoInfoSel.text = "Clicar em um modelo para editar. Shift/Ctrl+clique ou arrastar no vazio: vários.";
            textoTamanho.text = "Tamanho";
            textoDistancia.text = "Distância";
            barraVirar.SetValueWithoutNotify(0f);
            barraInclinaX.SetValueWithoutNotify(0f);
            barraInclinaZ.SetValueWithoutNotify(0f);
            textoVirar.text = textoInclinaX.text = textoInclinaZ.text = "0°";
            UIFabrica.DefinirTexto(botaoPapel, "Tipo");
            UIFabrica.DefinirTexto(botaoMovimento, "Movimento");
            UIFabrica.DefinirTexto(botaoAnimacao, "Animação");
            UIFabrica.DefinirTexto(botaoSuporte, "Suporte");
            botaoMovimento.gameObject.SetActive(true);
            botaoAnimacao.gameObject.SetActive(true);
            return;
        }

        var d = selecionado.Dados;
        var m = selecionado.Modelo;
        textoNomeSel.text = string.IsNullOrEmpty(d.nomeModelo) ? "Modelo" : d.nomeModelo;

        if (selecao.Count > 1)
        {
            textoNomeSel.text = $"{selecao.Count} selecionados";
            textoInfoSel.text = $"As mudanças valem para todos.\nValores mostrados: {d.nomeModelo} (último clicado).";
            AtualizarRotulos(d, m);
            return;
        }

        string info = m.TemAnimacao
            ? $"Com animação ({m.Animacoes.Length} clipe{(m.Animacoes.Length > 1 ? "s" : "")})"
            : "Sem animação";
        if (selecionado.EhAnimal)
        {
            int ordem = 0, i = 0;
            foreach (var o in montador.Objetos)
            {
                if (!o.EhAnimal) continue;
                i++;
                if (o == selecionado) { ordem = i; break; }
            }
            info += $"\nAparece com {ordem} dedo{(ordem > 1 ? "s" : "")} ou mais";
        }
        else info += "\nSempre visível";
        info += m.Pesado
            ? $"\n<color=#F3A48E>Pesado: {m.Triangulos / 1000}k triâng. · {m.Malhas} malhas</color>"
            : $"\n{m.Triangulos / 1000f:0.#}k triângulos por cópia";
        textoInfoSel.text = info;
        AtualizarRotulos(d, m);
    }

    private void AtualizarRotulos(DadosObjeto d, ModeloGlb m)
    {
        UIFabrica.DefinirTexto(botaoPapel, selecionado.EhAnimal ? "Tipo: Animal" : "Tipo: Decoração");

        botaoMovimento.gameObject.SetActive(selecionado.EhAnimal);
        UIFabrica.DefinirTexto(botaoMovimento,
            "Movimento: " + (d.movimento == TipoMovimento.Flutuar ? "Flutuar" : "Parado"));

        UIFabrica.DefinirTexto(botaoSuporte, "Suporte: " + NomeSuporte(d.suporte));

        botaoAnimacao.gameObject.SetActive(selecionado.TemAnimacao);
        botaoAnimacao.interactable = m.Animacoes.Length > 1;
        UIFabrica.DefinirTexto(botaoAnimacao, "Animação: " + d.animacao);

        AtualizarValores();
    }

    // ------------------------------------------------------------------ contorno da seleção

    private LineRenderer NovoContorno()
    {
        if (materialContorno == null)
        {
            var shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
            materialContorno = new Material(shader);
        }

        var go = new GameObject("ContornoSelecao");
        var lr = go.AddComponent<LineRenderer>();
        lr.useWorldSpace = true;
        lr.positionCount = cantos.Length;
        lr.numCornerVertices = 0;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        lr.sharedMaterial = materialContorno;
        contornos.Add(lr);
        return lr;
    }

    private void AtualizarContorno()
    {
        int usados = 0;
        foreach (var s in selecao)
        {
            if (s == null || s.Colisor == null) continue;
            var lr = usados < contornos.Count ? contornos[usados] : NovoContorno();
            Desenhar(lr, s, s == selecionado);
            usados++;
        }
        for (int i = usados; i < contornos.Count; i++)
            if (contornos[i] != null) contornos[i].enabled = false;
    }

    private void Desenhar(LineRenderer lr, ModeloInstanciado s, bool principal)
    {
        var tr = s.transform;
        var c = s.Colisor.center;
        var e = s.Colisor.size * 0.5f;

        Vector3 P(float x, float y, float z) => tr.TransformPoint(c + new Vector3(e.x * x, e.y * y, e.z * z));
        Vector3 b0 = P(-1, -1, -1), b1 = P(1, -1, -1), b2 = P(1, -1, 1), b3 = P(-1, -1, 1);
        Vector3 t0 = P(-1, 1, -1), t1 = P(1, 1, -1), t2 = P(1, 1, 1), t3 = P(-1, 1, 1);

        // Caminho único que passa pelas 12 arestas da caixa
        cantos[0] = b0; cantos[1] = b1; cantos[2] = b2; cantos[3] = b3;
        cantos[4] = b0; cantos[5] = t0; cantos[6] = t1; cantos[7] = b1;
        cantos[8] = t1; cantos[9] = t2; cantos[10] = b2; cantos[11] = t2;
        cantos[12] = t3; cantos[13] = b3; cantos[14] = t3; cantos[15] = t0;

        var cor = principal ? UIFabrica.CorDestaque : new Color(1f, 0.96f, 0.75f, 0.85f);
        lr.startColor = lr.endColor = cor;
        lr.widthMultiplier = Mathf.Clamp(tr.lossyScale.x * (principal ? 0.02f : 0.012f), 0.008f, 0.08f);
        lr.SetPositions(cantos);
        lr.enabled = true;
    }
}
