using System;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Faz a ponte entre o menu e as cenas.
///
/// Uma cena personalizada não é uma cena Unity nova: ela abre a cena-base escolhida
/// (Aquario, Jardin ou Cerrado), aproveitando ambiente, câmera, silhueta, áudio e o
/// servidor de visão, e então o MontadorCenaPersonalizada troca os animais originais
/// pelos modelos GLB do usuário.
/// </summary>
public static class SessaoCena
{
    public enum Modo { Jogar, Editar }

    /// <summary>
    /// Como as cenas são carregadas. Se o projeto já tem um carregador próprio
    /// (tela de loading, fade etc.), basta trocar esta função na inicialização.
    /// </summary>
    public static Action<string> CarregarCenaUnity = CarregadorPadrao;

    public static void CarregadorPadrao(string nome) => SceneManager.LoadScene(nome);

    /// <summary>Cena personalizada em uso na cena atual (null nas cenas fixas e no menu).</summary>
    public static DadosCena CenaAtual { get; private set; }
    public static Modo ModoAtual { get; private set; }
    public static bool EmCenaPersonalizada => CenaAtual != null;

    private static DadosCena pendente;
    private static Modo modoPendente;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reiniciar()
    {
        // Necessário quando "Enter Play Mode Options" desliga o domain reload.
        pendente = null;
        CenaAtual = null;
        CarregarCenaUnity = CarregadorPadrao;
        SceneManager.sceneLoaded -= AoCarregarCena;
        SceneManager.sceneLoaded += AoCarregarCena;
    }

    // ------------------------------------------------------------------ API

    public static void AbrirFixa(string cenaUnity)
    {
        pendente = null;
        CarregarCenaUnity(cenaUnity);
    }

    public static void Jogar(DadosCena cena) => Abrir(cena, Modo.Jogar);
    public static void Editar(DadosCena cena) => Abrir(cena, Modo.Editar);

    public static void VoltarAoMenu()
    {
        pendente = null;
        CarregarCenaUnity(CenasFixas.CenaMenu);
    }

    public static bool CenaBaseDisponivel(string cenaUnity) =>
        !string.IsNullOrEmpty(cenaUnity) && Application.CanStreamedLevelBeLoaded(cenaUnity);

    // ------------------------------------------------------------------ interno

    private static void Abrir(DadosCena cena, Modo modo)
    {
        if (cena == null) return;

        if (!CenaBaseDisponivel(cena.cenaBase))
        {
            Debug.LogError($"A cena-base '{cena.cenaBase}' não está no Build Profile / Build Settings.");
            return;
        }

        pendente = cena;
        modoPendente = modo;
        CarregarCenaUnity(cena.cenaBase);
    }

    private static void AoCarregarCena(Scene cenaCarregada, LoadSceneMode modoCarga)
    {
        if (modoCarga != LoadSceneMode.Single) return;

        // O pedido vale só para a próxima carga: se a cena for aberta de outro jeito
        // (ex.: botão antigo do menu), ela abre normal, sem modelos personalizados.
        CenaAtual = null;
        var pedido = pendente;
        pendente = null;

        if (pedido == null || cenaCarregada.name != pedido.cenaBase) return;

        CenaAtual = pedido;
        ModoAtual = modoPendente;

        var go = new GameObject("[CenaPersonalizada]");
        SceneManager.MoveGameObjectToScene(go, cenaCarregada);
        go.AddComponent<MontadorCenaPersonalizada>().Iniciar(pedido, modoPendente);
    }
}
