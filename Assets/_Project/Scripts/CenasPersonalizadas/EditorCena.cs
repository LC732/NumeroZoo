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
/// - O modelo só se move na tela (a distância da câmera fica fixa), muda de tamanho e gira.
/// - A câmera (silhueta da criança) continua ligada para ajudar a posicionar os bichos.
///
/// Mouse: clique seleciona · arrastar move · rodinha muda o tamanho · botão direito gira
/// Teclado: Q/E girar · Del apagar · Ctrl+D duplicar · Ctrl+S salvar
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
    private Camera camFundo;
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

    private ModeloInstanciado selecionado;
    private bool alterado;
    private bool ocupado;

    // arraste
    private bool botaoPressionado, arrastando;
    private Vector2 mouseInicio, mouseAnterior;
    private Plane planoArraste;
    private Vector3 deslocamentoArraste;

    // contorno da seleção
    private LineRenderer contorno;
    private readonly Vector3[] cantos = new Vector3[16];

    // UI
    private TextMeshProUGUI textoContador, textoNomeSel, textoInfoSel, textoTamanho;
    private Button botaoPapel, botaoMovimento, botaoAnimacao, botaoGiro, botaoPrevia;
    private CanvasGroup grupoSelecao;

    // ------------------------------------------------------------------ início / fim

    public void Iniciar(MontadorCenaPersonalizada dono, int falhasAoCarregar)
    {
        montador = dono;
        cam = Camera.main != null ? Camera.main : FindFirstObjectByType<Camera>();
        if (cam != null) rectOriginalCamera = cam.rect;

        try { AoAbrirEditor?.Invoke(); }
        catch (Exception e) { Debug.LogException(e); }

        CriarContorno();
        CriarInterface();
        CriarCameraFundo();
        AdaptarCanvasesDaCena();
        AtualizarContador();
        Selecionar(null);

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
        if (camFundo != null) Destroy(camFundo.gameObject);
        if (canvas != null) Destroy(canvas.gameObject);
        if (contorno != null) Destroy(contorno.gameObject);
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

        // --- clique / arraste
        if (EntradaEditor.EsquerdoApertou && naCena)
            AoPressionar(mouse);

        if (botaoPressionado)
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

        // --- atalhos do selecionado
        if (selecionado != null)
        {
            if (EntradaEditor.DireitoSegurando && naCena && !arrastando)
            {
                float dx = mouse.x - mouseAnterior.x;
                if (Mathf.Abs(dx) > 0.01f) Girar(dx * 0.4f);
            }

            float rolagem = EntradaEditor.Rolagem;
            if (rolagem != 0f && naCena) Escalar(rolagem > 0 ? FatorEscala : 1f / FatorEscala);

            if (EntradaEditor.Apertou(EntradaEditor.Tecla.Q)) Girar(-PassoGiro);
            if (EntradaEditor.Apertou(EntradaEditor.Tecla.E)) Girar(PassoGiro);
            if (EntradaEditor.Apertou(EntradaEditor.Tecla.Delete)) ApagarSelecionado();
            if (EntradaEditor.Ctrl && EntradaEditor.Apertou(EntradaEditor.Tecla.D)) Duplicar();
        }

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

        if (!previaAjustada)
        {
            cam.rect = rectOriginalCamera;
            if (camFundo != null) camFundo.enabled = false;
            return;
        }

        float larguraBarraPx = LarguraBarra * canvas.scaleFactor;
        float livre = Mathf.Clamp01(1f - larguraBarraPx / Mathf.Max(1, Screen.width));
        cam.rect = new Rect(0f, (1f - livre) * 0.5f, livre, livre);
        if (camFundo != null) camFundo.enabled = true;
    }

    /// <summary>Câmera vazia que pinta o fundo das faixas em volta da prévia.</summary>
    private void CriarCameraFundo()
    {
        if (cam == null) return;
        var go = new GameObject("FundoEditor");
        camFundo = go.AddComponent<Camera>();
        camFundo.clearFlags = CameraClearFlags.SolidColor;
        camFundo.backgroundColor = UIFabrica.CorFundo;
        camFundo.cullingMask = 0;
        camFundo.depth = cam.depth - 1;
        camFundo.rect = new Rect(0, 0, 1, 1);
    }

    private void AlternarPrevia()
    {
        previaAjustada = !previaAjustada;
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
            if (canvasesCena.Exists(a => a.canvas == c)) continue;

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

    private void AtualizarCanvasesDaCena()
    {
        if (cam == null) return;

        // Canvas criados depois (ex.: prefab de configurações instanciado pela cena)
        if (Time.unscaledTime >= proximaBuscaCanvas)
        {
            proximaBuscaCanvas = Time.unscaledTime + 1f;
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
        var raio = cam.ScreenPointToRay(mouse);
        var alvo = ObjetoSobRaio(raio);
        Selecionar(alvo);

        botaoPressionado = arrastando = false;
        if (alvo == null) return;

        // Plano de frente para a câmera passando pelo modelo: arrastar move só na tela.
        Vector3 pos = alvo.transform.position;
        planoArraste = new Plane(-cam.transform.forward, pos);

        if (planoArraste.Raycast(raio, out float d))
        {
            deslocamentoArraste = pos - raio.GetPoint(d);
            mouseInicio = mouse;
            botaoPressionado = true;
        }
    }

    private void Arrastar(Vector2 mouse)
    {
        if (selecionado == null) return;

        // Não deixa o modelo sair da área da câmera
        var r = cam.pixelRect;
        mouse.x = Mathf.Clamp(mouse.x, r.xMin, r.xMax);
        mouse.y = Mathf.Clamp(mouse.y, r.yMin, r.yMax);

        var raio = cam.ScreenPointToRay(mouse);
        if (!planoArraste.Raycast(raio, out float d)) return;

        MoverParaMundo(selecionado, raio.GetPoint(d) + deslocamentoArraste);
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

    private void Selecionar(ModeloInstanciado mi)
    {
        selecionado = mi;
        AtualizarPainel();
    }

    // ------------------------------------------------------------------ transformações

    private void MoverParaMundo(ModeloInstanciado mi, Vector3 posMundo)
    {
        var pai = mi.transform.parent;
        Vector3 local = pai != null ? pai.InverseTransformPoint(posMundo) : posMundo;
        mi.DefinirPose(local, mi.transform.localRotation, mi.transform.localScale.x);
        alterado = true;
    }

    private void Escalar(float fator)
    {
        if (selecionado == null) return;
        var t = selecionado.transform;
        selecionado.DefinirPose(t.localPosition, t.localRotation, t.localScale.x * fator);
        alterado = true;
        AtualizarValores();
    }

    /// <summary>Gira em volta do eixo vertical (vira o bicho para a esquerda/direita).</summary>
    private void Girar(float graus)
    {
        if (selecionado == null) return;
        var t = selecionado.transform;
        selecionado.DefinirPose(t.localPosition, Quaternion.Euler(0f, graus, 0f) * t.localRotation, t.localScale.x);
        alterado = true;
        AtualizarValores();
    }

    /// <summary>Deixa o modelo de frente para a câmera de novo.</summary>
    private void OlharParaCamera()
    {
        if (selecionado == null) return;
        var t = selecionado.transform;
        selecionado.DefinirPose(t.localPosition, ViradoParaCamera(), t.localScale.x);
        alterado = true;
        AtualizarValores();
    }

    /// <summary>Ângulo do modelo em relação a "de frente para a câmera" (0° = olhando para a criança).</summary>
    private float AnguloAtual()
    {
        if (selecionado == null || cam == null) return 0f;
        Vector3 frente = selecionado.transform.forward; frente.y = 0f;
        Vector3 paraCamera = -cam.transform.forward; paraCamera.y = 0f;
        if (frente.sqrMagnitude < 1e-4f || paraCamera.sqrMagnitude < 1e-4f) return 0f;
        return Vector3.SignedAngle(paraCamera, frente, Vector3.up);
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

    private Quaternion ViradoParaCamera()
    {
        Vector3 paraCamera = -cam.transform.forward;
        paraCamera.y = 0f;
        return paraCamera.sqrMagnitude < 1e-4f ? Quaternion.identity : Quaternion.LookRotation(paraCamera);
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

            var rotacao = ViradoParaCamera();
            string nome = Path.GetFileNameWithoutExtension(caminho);
            ModeloInstanciado primeiro = null;

            for (int i = 0; i < quantidade; i++)
            {
                Vector3 pos = papel == PapelObjeto.Animal
                    ? LugarDoAnimal(primeiroIndice + i)
                    : cam.ViewportToWorldPoint(new Vector3(0.5f, 0.15f, ProfundidadeReferencia()));

                var dados = new DadosObjeto
                {
                    id = DadosObjeto.NovoId(),
                    arquivoModelo = arquivo,
                    nomeModelo = nome,
                    papel = papel,
                    // Sem animação própria, o animal flutua para não parecer "parado demais".
                    movimento = modelo.TemAnimacao ? TipoMovimento.Parado : TipoMovimento.Flutuar,
                    animacao = modelo.Animacoes.Length > 0 ? modelo.Animacoes[0] : "",
                    posicao = montador.Raiz.InverseTransformPoint(pos),
                    rotacao = rotacao.eulerAngles,
                    escala = EscalaVisivel(pos)
                };

                var mi = await montador.CriarObjeto(dados);
                if (this == null) return;
                if (primeiro == null) primeiro = mi;
            }

            montador.AtualizarCriaturas();
            alterado = true;
            Selecionar(primeiro);
            AtualizarContador();

            string sobreAnimacao = modelo.TemAnimacao
                ? $"com animação ({modelo.Animacoes.Length} clipe{(modelo.Animacoes.Length > 1 ? "s" : "")})"
                : "sem animação";
            string copias = quantidade > 1 ? $" - {quantidade} cópias criadas" : "";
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
        if (selecionado == null || ocupado) return;

        if (selecionado.EhAnimal && montador.ContarAnimais() >= CenasFixas.MaxAnimais)
        {
            Aviso($"Limite de {CenasFixas.MaxAnimais} animais atingido.");
            return;
        }

        ocupado = true;
        try
        {
            selecionado.CopiarTransformParaDados();
            var dados = selecionado.Dados.Clonar();

            // A cópia aparece ao lado, na mesma distância da câmera.
            Vector3 posMundo = selecionado.transform.position +
                               cam.transform.right * (selecionado.transform.localScale.x * 1.2f);
            dados.posicao = montador.Raiz.InverseTransformPoint(posMundo);

            var novo = await montador.CriarObjeto(dados);
            if (this == null || novo == null) return;

            montador.AtualizarCriaturas();
            alterado = true;
            Selecionar(novo);
            AtualizarContador();
        }
        finally { ocupado = false; }
    }

    private void ApagarSelecionado()
    {
        if (selecionado == null) return;
        montador.Remover(selecionado);
        Selecionar(null);
        alterado = true;
        AtualizarContador();
    }

    // ------------------------------------------------------------------ propriedades do selecionado

    private void AlternarPapel()
    {
        if (selecionado == null) return;
        var d = selecionado.Dados;

        if (d.papel == PapelObjeto.Decoracao && montador.ContarAnimais() >= CenasFixas.MaxAnimais)
        {
            Aviso($"Limite de {CenasFixas.MaxAnimais} animais atingido.");
            return;
        }

        d.papel = d.papel == PapelObjeto.Animal ? PapelObjeto.Decoracao : PapelObjeto.Animal;
        selecionado.AplicarPapel(montador.ConfigModelos, montador.Particula);
        if (selecionado.Criatura != null) selecionado.Criatura.Pausada = true;

        montador.AtualizarCriaturas();
        alterado = true;
        AtualizarPainel();
        AtualizarContador();
    }

    /// <summary>Alterna entre Parado e Flutuar ("Passear" mudaria a distância da câmera, então fica de fora).</summary>
    private void AlternarMovimento()
    {
        if (selecionado == null || !selecionado.EhAnimal) return;
        var d = selecionado.Dados;
        d.movimento = d.movimento == TipoMovimento.Flutuar ? TipoMovimento.Parado : TipoMovimento.Flutuar;
        selecionado.AplicarMovimento(montador.ConfigModelos);
        alterado = true;
        AtualizarPainel();
    }

    private void ProximaAnimacao()
    {
        if (selecionado == null) return;
        selecionado.ProximaAnimacao();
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
        var sub = UIFabrica.CriarTexto(b, "Ambiente: " + CenasFixas.Titulo(montador.Dados.cenaBase), 20, UIFabrica.CorTextoSuave);
        UIFabrica.Layout(sub, altura: 24);
        textoContador = UIFabrica.CriarTexto(b, "", 22, UIFabrica.CorTextoSuave);
        UIFabrica.Layout(textoContador, altura: 28);

        UIFabrica.CriarBotao(b, "+ Adicionar animal", () => PedirArquivo(PapelObjeto.Animal), UIFabrica.CorDestaque, -1, 52);
        UIFabrica.CriarBotao(b, "+ Adicionar decoração", () => PedirArquivo(PapelObjeto.Decoracao), null, -1, 48);

        UIFabrica.Espacador(b, 0, 0).GetComponent<LayoutElement>().preferredHeight = 4;
        UIFabrica.CriarDivisor(b);
        UIFabrica.CriarSecao(b, "Modelo selecionado");

        // --- grupo do selecionado (fica sempre no lugar; só desativa quando não há seleção)
        var grupo = UIFabrica.CriarColuna(b, 8);
        grupoSelecao = grupo.gameObject.AddComponent<CanvasGroup>();
        var g = grupo.transform;

        textoNomeSel = UIFabrica.CriarTexto(g, "", 26, UIFabrica.CorTexto, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
        UIFabrica.Layout(textoNomeSel, altura: 32);
        textoInfoSel = UIFabrica.CriarTexto(g, "", 19, UIFabrica.CorTextoSuave);
        textoInfoSel.textWrappingMode = TextWrappingModes.Normal;
        textoInfoSel.overflowMode = TextOverflowModes.Overflow;
        UIFabrica.Layout(textoInfoSel, altura: 48);

        // Tamanho:  [ - ]  Tamanho 1.20  [ + ]
        var linhaTam = UIFabrica.CriarLinha(g, 8, 52);
        UIFabrica.CriarBotao(linhaTam, "-", () => Escalar(1f / FatorEscala), null, 64, 52, 34);
        textoTamanho = UIFabrica.CriarTexto(linhaTam, "", 21, UIFabrica.CorTexto, TextAlignmentOptions.Center);
        UIFabrica.Layout(textoTamanho, 0, 52, 1);
        UIFabrica.CriarBotao(linhaTam, "+", () => Escalar(FatorEscala), null, 64, 52, 34);

        // Giro:  [ < ]  [ Giro 0° ] (clique = de frente)  [ > ]
        var linhaGiro = UIFabrica.CriarLinha(g, 8, 52);
        UIFabrica.CriarBotao(linhaGiro, "<", () => Girar(-PassoGiro), null, 64, 52, 30);
        botaoGiro = UIFabrica.CriarBotao(linhaGiro, "Giro 0°", OlharParaCamera, UIFabrica.CorLinha, 0, 52, 21);
        UIFabrica.Layout(botaoGiro, 0, 52, 1);
        UIFabrica.CriarBotao(linhaGiro, ">", () => Girar(PassoGiro), null, 64, 52, 30);

        botaoPapel = UIFabrica.CriarBotao(g, "Tipo", AlternarPapel, null, -1, 46, 22);
        botaoMovimento = UIFabrica.CriarBotao(g, "Movimento", AlternarMovimento, null, -1, 46, 22);
        botaoAnimacao = UIFabrica.CriarBotao(g, "Animação", ProximaAnimacao, null, -1, 46, 22);

        var linhaAcoes = UIFabrica.CriarLinha(g, 8, 46);
        Expandir(UIFabrica.CriarBotao(linhaAcoes, "Duplicar", Duplicar, null, -1, 46, 22));
        Expandir(UIFabrica.CriarBotao(linhaAcoes, "Apagar", ApagarSelecionado, UIFabrica.CorPerigo, -1, 46, 22));

        // --- empurra o resto para o rodapé da barra
        UIFabrica.Espacador(b, 0, 1);

        botaoPrevia = UIFabrica.CriarBotao(b, "Prévia", AlternarPrevia, UIFabrica.CorLinha, -1, 44, 20);
        AtualizarBotaoPrevia();

        var ajuda = UIFabrica.CriarTexto(b,
            "Arrastar: mover  ·  Rodinha: tamanho\nBotão direito ou Q/E: girar\nDel: apagar  ·  Ctrl+D: duplicar  ·  Ctrl+S: salvar",
            17, UIFabrica.CorTextoSuave, TextAlignmentOptions.TopLeft);
        ajuda.textWrappingMode = TextWrappingModes.Normal;
        ajuda.overflowMode = TextOverflowModes.Overflow;
        UIFabrica.Layout(ajuda, altura: 66);

        var linhaFim = UIFabrica.CriarLinha(b, 10, 54);
        Expandir(UIFabrica.CriarBotao(linhaFim, "Salvar", () => Salvar(false), UIFabrica.CorAzul, -1, 54));
        Expandir(UIFabrica.CriarBotao(linhaFim, "Sair", Sair, null, -1, 54));
    }

    private static void Expandir(Button b) => UIFabrica.Layout(b, 0, -1, 1);

    private void AtualizarContador()
    {
        int n = montador.ContarAnimais();
        textoContador.text = $"Animais: {n}/{CenasFixas.MaxAnimais}";
        textoContador.color = n == CenasFixas.MaxAnimais ? UIFabrica.CorTextoSuave : UIFabrica.CorDestaque;
    }

    private void AtualizarValores()
    {
        if (selecionado == null) return;
        textoTamanho.text = $"Tamanho {selecionado.transform.localScale.x:0.00}";
        UIFabrica.DefinirTexto(botaoGiro, $"Giro {Mathf.RoundToInt(AnguloAtual())}°");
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
            textoInfoSel.text = "Clicar em um modelo na cena para editar.";
            textoTamanho.text = "Tamanho";
            UIFabrica.DefinirTexto(botaoGiro, "Giro");
            UIFabrica.DefinirTexto(botaoPapel, "Tipo");
            UIFabrica.DefinirTexto(botaoMovimento, "Movimento");
            UIFabrica.DefinirTexto(botaoAnimacao, "Animação");
            botaoMovimento.gameObject.SetActive(true);
            botaoAnimacao.gameObject.SetActive(true);
            return;
        }

        var d = selecionado.Dados;
        var m = selecionado.Modelo;
        textoNomeSel.text = string.IsNullOrEmpty(d.nomeModelo) ? "Modelo" : d.nomeModelo;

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
        textoInfoSel.text = info;

        UIFabrica.DefinirTexto(botaoPapel, selecionado.EhAnimal ? "Tipo: Animal" : "Tipo: Decoração");

        botaoMovimento.gameObject.SetActive(selecionado.EhAnimal);
        UIFabrica.DefinirTexto(botaoMovimento,
            "Movimento: " + (d.movimento == TipoMovimento.Flutuar ? "Flutuar" : "Parado"));

        botaoAnimacao.gameObject.SetActive(selecionado.TemAnimacao);
        botaoAnimacao.interactable = m.Animacoes.Length > 1;
        UIFabrica.DefinirTexto(botaoAnimacao, "Animação: " + d.animacao);

        AtualizarValores();
    }

    // ------------------------------------------------------------------ contorno da seleção

    private void CriarContorno()
    {
        var go = new GameObject("ContornoSelecao");
        contorno = go.AddComponent<LineRenderer>();
        contorno.useWorldSpace = true;
        contorno.positionCount = cantos.Length;
        contorno.numCornerVertices = 0;
        contorno.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        contorno.receiveShadows = false;

        var shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader != null) contorno.material = new Material(shader);
        contorno.startColor = contorno.endColor = UIFabrica.CorDestaque;
        contorno.enabled = false;
    }

    private void AtualizarContorno()
    {
        if (contorno == null) return;
        if (selecionado == null || selecionado.Colisor == null)
        {
            contorno.enabled = false;
            return;
        }

        var tr = selecionado.transform;
        var c = selecionado.Colisor.center;
        var e = selecionado.Colisor.size * 0.5f;

        Vector3 P(float x, float y, float z) => tr.TransformPoint(c + new Vector3(e.x * x, e.y * y, e.z * z));
        Vector3 b0 = P(-1, -1, -1), b1 = P(1, -1, -1), b2 = P(1, -1, 1), b3 = P(-1, -1, 1);
        Vector3 t0 = P(-1, 1, -1), t1 = P(1, 1, -1), t2 = P(1, 1, 1), t3 = P(-1, 1, 1);

        // Caminho único que passa pelas 12 arestas da caixa
        cantos[0] = b0; cantos[1] = b1; cantos[2] = b2; cantos[3] = b3;
        cantos[4] = b0; cantos[5] = t0; cantos[6] = t1; cantos[7] = b1;
        cantos[8] = t1; cantos[9] = t2; cantos[10] = b2; cantos[11] = t2;
        cantos[12] = t3; cantos[13] = b3; cantos[14] = t3; cantos[15] = t0;

        contorno.widthMultiplier = Mathf.Clamp(tr.lossyScale.x * 0.02f, 0.01f, 0.08f);
        contorno.SetPositions(cantos);
        contorno.enabled = true;
    }
}
