using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

/// <summary>
/// Criado automaticamente pela SessaoCena quando uma cena personalizada é aberta.
/// Não precisa ser colocado em nenhuma cena.
///
/// 1. Acha o GerenciadorCriaturas da cena-base e esconde os animais originais.
/// 2. Carrega os GLB salvos e cria os objetos.
/// 3. Entrega os "animais" ao gerenciador (que liga/desliga conforme os dedos).
/// 4. No modo Editar, adiciona o EditorCena.
/// </summary>
public class MontadorCenaPersonalizada : MonoBehaviour
{
    public DadosCena Dados { get; private set; }
    public SessaoCena.Modo Modo { get; private set; }
    public ImportadorGlb Importador { get; private set; }
    public GerenciadorCriaturas Gerenciador { get; private set; }
    public Transform Raiz { get; private set; }
    public ParticleSystem Particula { get; private set; }
    public bool Pronto { get; private set; }

    /// <summary>Ambiente gerado por código (Penhasco/Tronco), ou null no cenário original.</summary>
    public AmbienteProcedural Ambiente { get; private set; }

    /// <summary>Os bichos encostam numa superfície (Penhasco/Tronco)? No Campo e nos originais, não.</summary>
    public bool EncaixaNaSuperficie => Ambiente != null && Ambiente.EncaixaNaSuperficie;

    private static readonly TipoSuporte[] SuportesOriginais =
        { TipoSuporte.Nenhum, TipoSuporte.Pedra, TipoSuporte.Toco, TipoSuporte.PosteNinho };

    public TipoSuporte[] SuportesDisponiveis => Ambiente != null ? Ambiente.SuportesDisponiveis : SuportesOriginais;
    public TipoSuporte SuportePadrao => Ambiente != null ? Ambiente.SuportePadrao : TipoSuporte.Nenhum;

    /// <summary>Configuração de movimento usada nos modelos importados.</summary>
    public ConfigMovimento ConfigModelos { get; } = new ConfigMovimento();

    public readonly List<ModeloInstanciado> Objetos = new List<ModeloInstanciado>();

    /// <summary>Posições (mundo) dos animais originais da cena-base, na ordem em que aparecem.</summary>
    public readonly List<Vector3> PosicoesOriginais = new List<Vector3>();

    public int ContarAnimais()
    {
        int n = 0;
        foreach (var o in Objetos) if (o != null && o.EhAnimal) n++;
        return n;
    }

    public void Iniciar(DadosCena dados, SessaoCena.Modo modo)
    {
        Dados = dados;
        Modo = modo;
    }

    private async void Start()
    {
        if (Dados == null) { Destroy(gameObject); return; }

        Importador = new ImportadorGlb(transform);
        Raiz = new GameObject("ObjetosPersonalizados").transform;
        Raiz.SetParent(transform, false);

        Gerenciador = FindFirstObjectByType<GerenciadorCriaturas>();
        if (Gerenciador == null)
        {
            Debug.LogWarning("Cena-base sem GerenciadorCriaturas. Criando um, mas nada vai chamar " +
                             "SetQuantidade nele: migrar o manager antigo desta cena para o genérico.");
            Gerenciador = gameObject.AddComponent<GerenciadorCriaturas>();
        }

        // A partícula da cena-base é reaproveitada nos animais importados.
        Particula = Gerenciador.ObterParticula();

        // As posições dos animais originais viram os "lugares" sugeridos para os novos
        // (mesmo layout em volta da criança que a cena já usa).
        foreach (var c in Gerenciador.Criaturas)
            if (c != null) PosicoesOriginais.Add(c.transform.position);
        Gerenciador.DefinirCriaturas(null); // esconde os animais originais

        // Ambiente procedural por cima da cena-base
        if (!string.IsNullOrEmpty(Dados.ambiente))
        {
            var cam = Camera.main != null ? Camera.main : FindFirstObjectByType<Camera>();
            Ambiente = AmbienteProcedural.Criar(Dados.ambiente, transform, cam);
            if (Ambiente != null) PosicoesOriginais.Clear(); // os lugares vêm do ambiente
        }

        Canvas canvasAviso = null;
        GameObject aviso = null;
        if (Dados.objetos.Count > 0)
        {
            canvasAviso = UIFabrica.CriarCanvas("CanvasCarregando", 900);
            aviso = UIFabrica.Carregando(canvasAviso.transform, "Carregando modelos...");
        }

        int falhas = 0;
        foreach (var dados in Dados.objetos.ToArray())
        {
            ModeloInstanciado mi = null;
            try { mi = await CriarObjeto(dados); }
            catch (Exception e) { Debug.LogException(e); }

            if (this == null) return; // cena trocada no meio do carregamento
            if (mi == null) falhas++;
        }

        if (aviso != null) Destroy(aviso);
        if (canvasAviso != null) Destroy(canvasAviso.gameObject);

        AtualizarCriaturas();

        if (Modo == SessaoCena.Modo.Editar)
        {
            Gerenciador.ModoEdicao = true;
            gameObject.AddComponent<EditorCena>().Iniciar(this, falhas);
        }
        else if (falhas > 0)
        {
            Debug.LogWarning($"{falhas} modelo(s) da cena '{Dados.nome}' não puderam ser carregados.");
        }

        Pronto = true;
    }

    private void OnDestroy()
    {
        Importador?.Dispose();
    }

    // ------------------------------------------------------------------ objetos

    /// <summary>Carrega o GLB (se preciso) e cria o objeto na cena. Retorna null se falhar.</summary>
    public async Task<ModeloInstanciado> CriarObjeto(DadosObjeto dados)
    {
        if (!RepositorioCenas.ModeloExiste(dados.arquivoModelo))
        {
            Debug.LogWarning($"Modelo '{dados.nomeModelo}' ({dados.arquivoModelo}) não existe mais.");
            return null;
        }

        var modelo = await Importador.CarregarAsync(RepositorioCenas.CaminhoModelo(dados.arquivoModelo));
        if (modelo == null || this == null) return null;

        var mi = ModeloInstanciado.Criar(modelo, dados, Raiz, ConfigModelos, Particula);
        mi.DefinirSelecionavel(Modo == SessaoCena.Modo.Editar);
        mi.ConfigurarAcessorio(Ambiente);
        if (Gerenciador.ModoEdicao && mi.Criatura != null) mi.Criatura.Pausada = true;
        Objetos.Add(mi);
        return mi;
    }

    public void Remover(ModeloInstanciado mi)
    {
        if (mi == null) return;
        Objetos.Remove(mi);
        Destroy(mi.gameObject);
        AtualizarCriaturas();
    }

    /// <summary>Repassa ao gerenciador a lista de animais, na ordem em que foram adicionados.</summary>
    public void AtualizarCriaturas()
    {
        Objetos.RemoveAll(o => o == null);

        var animais = new List<Criatura>();
        foreach (var o in Objetos)
            if (o.EhAnimal && o.Criatura != null) animais.Add(o.Criatura);

        Gerenciador.DefinirCriaturas(animais);

        foreach (var o in Objetos)
            if (!o.EhAnimal && !o.gameObject.activeSelf) o.gameObject.SetActive(true);
    }

    /// <summary>Atualiza Dados.objetos a partir do que está na cena.</summary>
    public void ColetarDados()
    {
        Objetos.RemoveAll(o => o == null);
        Dados.objetos.Clear();
        foreach (var o in Objetos)
        {
            o.CopiarTransformParaDados();
            Dados.objetos.Add(o.Dados);
        }
    }

    /// <summary>
    /// Nos ambientes procedurais, encosta o modelo na superfície (paredão/tronco) mantendo a posição
    /// na tela. No cenário original, não muda nada.
    /// </summary>
    public Vector3 AjustarPosicao(ModeloInstanciado mi, Vector3 pivoMundo)
    {
        if (!EncaixaNaSuperficie || mi == null) return pivoMundo;
        return Ambiente.Encaixar(pivoMundo, mi.LarguraMundo, mi.AlturaMundo, mi.ProfundidadeMundo, mi.Dados.afastamento,
                                 dentro: mi.Dados.suporte == TipoSuporte.Buraco);
    }

    /// <summary>Arquivos de modelo usados agora (para não serem apagados antes de salvar).</summary>
    public IEnumerable<string> ArquivosEmUso()
    {
        foreach (var o in Objetos)
            if (o != null) yield return o.Dados.arquivoModelo;
    }
}
