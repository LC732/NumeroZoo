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
/// Pensado para ser simples: o modelo só se move "na tela" (para cima, baixo, esquerda, direita),
/// mantendo a mesma distância da câmera, e só muda de tamanho. Não há rotação nem altura em 3D;
/// os modelos ficam sempre virados para a câmera.
///
/// A câmera (silhueta da criança) continua ligada durante a edição, para a pessoa
/// posicionar os bichos em volta de si mesma.
///
/// Mouse: clique seleciona · arrastar move · rodinha muda o tamanho
/// Teclado: Del apagar · Ctrl+D duplicar · Ctrl+S salvar
/// </summary>
public class EditorCena : MonoBehaviour
{
    /// <summary>
    /// Chamado quando o editor abre. Se a câmera estiver desligada (ex.: a pessoa clicou
    /// "Agora não" no início), ligar aqui o ServidorPython / a silhueta.
    /// Ex.: EditorCena.AoAbrirEditor = () => FindFirstObjectByType&lt;ServidorPython&gt;()?.IniciarCamera();
    /// </summary>
    public static Action AoAbrirEditor;

    private const float FatorEscala = 1.12f;
    private const float LimiarArraste = 4f; // pixels antes de começar a mover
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
    private Canvas canvas;

    private ModeloInstanciado selecionado;
    private bool alterado;
    private bool ocupado;

    // arraste
    private bool botaoPressionado, arrastando;
    private Vector2 mouseInicio;
    private Plane planoArraste;
    private Vector3 deslocamentoArraste;

    // contorno da seleção
    private LineRenderer contorno;
    private readonly Vector3[] cantos = new Vector3[16];

    // UI
    private TextMeshProUGUI textoContador, textoNomeSel, textoInfoSel, textoTamanho;
    private Button botaoPapel, botaoMovimento, botaoAnimacao;
    private GameObject painelSelecao;

    // ------------------------------------------------------------------ início

    public void Iniciar(MontadorCenaPersonalizada dono, int falhasAoCarregar)
    {
        montador = dono;
        cam = Camera.main != null ? Camera.main : FindFirstObjectByType<Camera>();

        try { AoAbrirEditor?.Invoke(); }
        catch (Exception e) { Debug.LogException(e); }

        CriarContorno();
        CriarInterface();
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
            UIFabrica.Aviso(canvas.transform,
                "Cena vazia: usar \"+ Adicionar animal\" para importar um arquivo .glb.", 5f);
        }
    }

    private void OnDestroy()
    {
        if (canvas != null) Destroy(canvas.gameObject);
        if (contorno != null) Destroy(contorno.gameObject);
    }

    // ------------------------------------------------------------------ loop

    private void Update()
    {
        if (montador == null || canvas == null) return;
        if (cam == null) cam = Camera.main != null ? Camera.main : FindFirstObjectByType<Camera>();

        AtualizarContorno();

        bool bloqueado = ocupado || UIFabrica.ModaisAbertos > 0 || cam == null;
        if (bloqueado)
        {
            botaoPressionado = arrastando = false;
            return;
        }

        Vector2 mouse = EntradaEditor.PosicaoMouse;
        bool sobreUI = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();

        // --- clique / arraste
        if (EntradaEditor.EsquerdoApertou && !sobreUI)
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
            float rolagem = EntradaEditor.Rolagem;
            if (rolagem != 0f && !sobreUI) Escalar(rolagem > 0 ? FatorEscala : 1f / FatorEscala);

            if (EntradaEditor.Apertou(EntradaEditor.Tecla.Delete)) ApagarSelecionado();
            if (EntradaEditor.Ctrl && EntradaEditor.Apertou(EntradaEditor.Tecla.D)) Duplicar();
        }

        if (EntradaEditor.Ctrl && EntradaEditor.Apertou(EntradaEditor.Tecla.S)) Salvar(false);
    }

    // ------------------------------------------------------------------ seleção e arraste 2D

    private void AoPressionar(Vector2 mouse)
    {
        var raio = cam.ScreenPointToRay(mouse);
        var alvo = ObjetoSobRaio(raio);
        Selecionar(alvo);

        botaoPressionado = arrastando = false;
        if (alvo == null) return;

        // Plano de frente para a câmera passando pelo modelo: arrastar move só na tela,
        // a distância até a câmera não muda (então o tamanho aparente também não).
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

        // Não deixa o modelo sair da tela
        mouse.x = Mathf.Clamp(mouse.x, 0f, Screen.width);
        mouse.y = Mathf.Clamp(mouse.y, 0f, Screen.height);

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
        AtualizarTamanho();
    }

    // ------------------------------------------------------------------ lugares e tamanhos iniciais

    /// <summary>Distância "típica" dos animais até a câmera nesta cena.</summary>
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
            UIFabrica.Aviso(canvas.transform, $"A cena já tem {CenasFixas.MaxAnimais} animais (o máximo).");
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
            UIFabrica.Aviso(canvas.transform, $"\"{nome}\" importado {sobreAnimacao}{copias}.", 4f);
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
            UIFabrica.Aviso(canvas.transform, $"Limite de {CenasFixas.MaxAnimais} animais atingido.");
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
            UIFabrica.Aviso(canvas.transform, $"Limite de {CenasFixas.MaxAnimais} animais atingido.");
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

    /// <summary>Alterna entre Parado e Flutuar (o "Passear" mudaria a distância da câmera, então fica de fora).</summary>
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
            UIFabrica.Aviso(canvas.transform, "Cena salva." + extra, extra.Length > 0 ? 5f : 2.5f);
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
        UIFabrica.CriarBotao(rodape, "Cancelar", () => Destroy(modal));
        UIFabrica.CriarBotao(rodape, "Sair sem salvar", () => { Destroy(modal); SessaoCena.VoltarAoMenu(); }, UIFabrica.CorPerigo);
        UIFabrica.CriarBotao(rodape, "Salvar e sair", () => { Destroy(modal); Salvar(true); }, UIFabrica.CorDestaque);
    }

    // ------------------------------------------------------------------ interface

    private void CriarInterface()
    {
        canvas = UIFabrica.CriarCanvas("EditorCenaUI", 500);
        var raiz = canvas.transform;

        // --- barra superior
        var barra = UIFabrica.CriarImagem(raiz, UIFabrica.CorPainel, "BarraSuperior");
        var rtBarra = barra.rectTransform;
        rtBarra.anchorMin = new Vector2(0, 1);
        rtBarra.anchorMax = new Vector2(1, 1);
        rtBarra.pivot = new Vector2(0.5f, 1);
        rtBarra.sizeDelta = new Vector2(0, 84);

        var linha = UIFabrica.CriarLinha(barra.transform, 12, -1, 14);
        UIFabrica.Esticar(linha);

        var titulo = UIFabrica.CriarTexto(linha, "", 28, UIFabrica.CorTexto, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
        UIFabrica.Layout(titulo, 200, 56, 1);
        titulo.text = $"{montador.Dados.nome}  <size=22><color=#BBC6D6>({CenasFixas.Titulo(montador.Dados.cenaBase)})</color></size>";

        textoContador = UIFabrica.CriarTexto(linha, "", 24, UIFabrica.CorTextoSuave, TextAlignmentOptions.MidlineRight);
        UIFabrica.Layout(textoContador, 180, 56);

        UIFabrica.CriarBotao(linha, "+ Adicionar animal", () => PedirArquivo(PapelObjeto.Animal), UIFabrica.CorDestaque);
        UIFabrica.CriarBotao(linha, "+ Decoração", () => PedirArquivo(PapelObjeto.Decoracao));
        UIFabrica.CriarBotao(linha, "Salvar", () => Salvar(false), UIFabrica.CorAzul, 130);
        UIFabrica.CriarBotao(linha, "Sair", Sair, null, 110);

        // --- painel do objeto selecionado (lado direito)
        var painel = UIFabrica.CriarImagem(raiz, UIFabrica.CorPainel, "PainelSelecao");
        painelSelecao = painel.gameObject;
        var rtPainel = painel.rectTransform;
        rtPainel.anchorMin = rtPainel.anchorMax = new Vector2(1, 1);
        rtPainel.pivot = new Vector2(1, 1);
        rtPainel.anchoredPosition = new Vector2(-16, -100);
        rtPainel.sizeDelta = new Vector2(380, 0);

        var v = painel.gameObject.AddComponent<VerticalLayoutGroup>();
        v.padding = new RectOffset(18, 18, 18, 18);
        v.spacing = 10;
        v.childControlWidth = v.childControlHeight = true;
        v.childForceExpandWidth = true;
        v.childForceExpandHeight = false;
        painel.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        textoNomeSel = UIFabrica.CriarTexto(painel.transform, "", 28, UIFabrica.CorTexto, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
        UIFabrica.Layout(textoNomeSel, altura: 40);
        textoInfoSel = UIFabrica.CriarTexto(painel.transform, "", 21, UIFabrica.CorTextoSuave);
        textoInfoSel.textWrappingMode = TextWrappingModes.Normal;
        textoInfoSel.overflowMode = TextOverflowModes.Overflow;
        UIFabrica.Layout(textoInfoSel, altura: 58);

        // Tamanho: o controle principal, com botões grandes
        var rotuloTam = UIFabrica.CriarTexto(painel.transform, "Tamanho", 22, UIFabrica.CorTextoSuave);
        UIFabrica.Layout(rotuloTam, altura: 30);
        var linhaTam = UIFabrica.CriarLinha(painel.transform, 10, 64);
        Expandir(UIFabrica.CriarBotao(linhaTam, "-", () => Escalar(1f / FatorEscala), null, -1, 64, 40));
        textoTamanho = UIFabrica.CriarTexto(linhaTam, "", 24, UIFabrica.CorTexto, TextAlignmentOptions.Center);
        UIFabrica.Layout(textoTamanho, 90, 64);
        Expandir(UIFabrica.CriarBotao(linhaTam, "+", () => Escalar(FatorEscala), null, -1, 64, 40));

        botaoPapel = UIFabrica.CriarBotao(painel.transform, "Tipo", AlternarPapel, null, -1, 50);
        botaoMovimento = UIFabrica.CriarBotao(painel.transform, "Movimento", AlternarMovimento, null, -1, 50);
        botaoAnimacao = UIFabrica.CriarBotao(painel.transform, "Animação", ProximaAnimacao, null, -1, 50);

        var linhaAcoes = UIFabrica.CriarLinha(painel.transform, 10, 50);
        Expandir(UIFabrica.CriarBotao(linhaAcoes, "Duplicar", Duplicar, null, -1, 50));
        Expandir(UIFabrica.CriarBotao(linhaAcoes, "Apagar", ApagarSelecionado, UIFabrica.CorPerigo, -1, 50));

        // --- ajuda no rodapé
        var ajuda = UIFabrica.CriarImagem(raiz, new Color(0, 0, 0, 0.55f), "Ajuda");
        ajuda.raycastTarget = false;
        var rtAjuda = ajuda.rectTransform;
        rtAjuda.anchorMin = new Vector2(0, 0);
        rtAjuda.anchorMax = new Vector2(1, 0);
        rtAjuda.pivot = new Vector2(0.5f, 0);
        rtAjuda.sizeDelta = new Vector2(0, 44);
        var textoAjuda = UIFabrica.CriarTexto(ajuda.transform,
            "Clique: selecionar   ·   Arrastar: mover na tela   ·   Rodinha ou +/-: tamanho   ·   " +
            "Del: apagar   ·   Ctrl+D: duplicar   ·   Ctrl+S: salvar",
            20, UIFabrica.CorTextoSuave, TextAlignmentOptions.Center);
        UIFabrica.Esticar(textoAjuda.rectTransform, 6);
    }

    private static void Expandir(Button b) => UIFabrica.Layout(b, 0, -1, 1);

    private void AtualizarContador()
    {
        int n = montador.ContarAnimais();
        textoContador.text = $"Animais: {n}/{CenasFixas.MaxAnimais}";
        textoContador.color = n == CenasFixas.MaxAnimais ? UIFabrica.CorTextoSuave : new Color(1f, 0.8f, 0.35f);
    }

    private void AtualizarTamanho()
    {
        if (selecionado != null) textoTamanho.text = selecionado.transform.localScale.x.ToString("0.00");
    }

    private void AtualizarPainel()
    {
        if (painelSelecao == null) return;
        painelSelecao.SetActive(selecionado != null);
        if (selecionado == null) return;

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

        AtualizarTamanho();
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
        contorno.startColor = contorno.endColor = new Color(1f, 0.85f, 0.1f, 1f);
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
