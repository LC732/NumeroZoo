using System;
using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// Escolha de arquivo.
/// - No Editor da Unity: janela nativa (EditorUtility.OpenFilePanel).
/// - Na build: navegador simples dentro do jogo (NavegadorArquivos), sem plugin nativo,
///   então funciona igual no Linux, Windows e macOS.
/// </summary>
public static class SeletorArquivo
{
    private const string ChaveUltimaPasta = "NumeroZoo.UltimaPastaGlb";

    /// <summary>Marcar para testar o navegador interno dentro do Editor.</summary>
    public static bool UsarNavegadorInternoNoEditor = false;

    public static void Escolher(Transform canvas, string titulo, string extensao, Action<string> aoEscolher)
    {
#if UNITY_EDITOR
        if (!UsarNavegadorInternoNoEditor)
        {
            string caminho = UnityEditor.EditorUtility.OpenFilePanel(titulo, UltimaPasta(), extensao.TrimStart('.'));
            if (!string.IsNullOrEmpty(caminho))
            {
                SalvarUltimaPasta(Path.GetDirectoryName(caminho));
                aoEscolher?.Invoke(caminho);
            }
            return;
        }
#endif
        NavegadorArquivos.Abrir(canvas, titulo, extensao, UltimaPasta(), caminho =>
        {
            SalvarUltimaPasta(Path.GetDirectoryName(caminho));
            aoEscolher?.Invoke(caminho);
        });
    }

    public static string UltimaPasta()
    {
        string p = PlayerPrefs.GetString(ChaveUltimaPasta, "");
        return !string.IsNullOrEmpty(p) && Directory.Exists(p) ? p : NavegadorArquivos.PastaPessoal();
    }

    private static void SalvarUltimaPasta(string pasta)
    {
        if (string.IsNullOrEmpty(pasta)) return;
        PlayerPrefs.SetString(ChaveUltimaPasta, pasta);
        PlayerPrefs.Save();
    }
}

/// <summary>Navegador de arquivos dentro do jogo (lista de pastas e arquivos com a extensão pedida).</summary>
public class NavegadorArquivos : MonoBehaviour
{
    private const int MaxItens = 400;

    private string extensao;
    private Action<string> aoEscolher;
    private string pastaAtual;

    private TMP_InputField campoCaminho;
    private RectTransform conteudo;
    private TextMeshProUGUI textoStatus;

    public static string PastaPessoal() => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    public static NavegadorArquivos Abrir(Transform canvas, string titulo, string extensao, string pastaInicial,
                                          Action<string> aoEscolher)
    {
        var modal = UIFabrica.CriarModal(canvas, titulo, out var corpo, 1200);
        var nav = modal.AddComponent<NavegadorArquivos>();
        nav.extensao = extensao.StartsWith(".") ? extensao : "." + extensao;
        nav.aoEscolher = aoEscolher;
        nav.Construir(corpo);
        nav.IrPara(Directory.Exists(pastaInicial) ? pastaInicial : PastaPessoal());
        return nav;
    }

    private void Construir(RectTransform corpo)
    {
        // atalhos
        var atalhos = UIFabrica.CriarLinha(corpo, 10, 52);
        UIFabrica.CriarBotao(atalhos, "Pasta pessoal", () => IrPara(PastaPessoal()), null, -1, 50);
        foreach (var (rotulo, caminho) in PastasComuns())
        {
            string c = caminho;
            UIFabrica.CriarBotao(atalhos, rotulo, () => IrPara(c), null, -1, 50);
        }
        if (Application.platform == RuntimePlatform.WindowsPlayer || Application.platform == RuntimePlatform.WindowsEditor)
            UIFabrica.CriarBotao(atalhos, "Unidades", MostrarUnidades, null, -1, 50);

        // caminho
        var linhaCaminho = UIFabrica.CriarLinha(corpo, 10, 56);
        UIFabrica.CriarBotao(linhaCaminho, "Acima", Subir, null, 120, 54);
        campoCaminho = UIFabrica.CriarInput(linhaCaminho, "Caminho da pasta ou do arquivo .glb", "", 0, 54);
        campoCaminho.onSubmit.AddListener(_ => IrParaCampo());
        UIFabrica.CriarBotao(linhaCaminho, "Ir", IrParaCampo, UIFabrica.CorAzul, 90, 54);

        // lista
        var lista = UIFabrica.CriarLista(corpo, out conteudo, 4);
        UIFabrica.Layout(lista, altura: 520);

        // rodapé
        var rodape = UIFabrica.CriarLinha(corpo, 12, 60);
        textoStatus = UIFabrica.CriarTexto(rodape, "", 22, UIFabrica.CorTextoSuave);
        UIFabrica.Layout(textoStatus, 100, 56, 1);
        UIFabrica.CriarBotao(rodape, "Cancelar", () => Destroy(gameObject), null, 160);
    }

    private static IEnumerable<(string, string)> PastasComuns()
    {
        string casa = PastaPessoal();
        foreach (var nome in new[] { "Downloads", "Transferências" })
        {
            string p = Path.Combine(casa, nome);
            if (Directory.Exists(p)) { yield return ("Downloads", p); break; }
        }

        string desktop = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
        if (!string.IsNullOrEmpty(desktop) && Directory.Exists(desktop))
            yield return ("Área de trabalho", desktop);

        string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        if (!string.IsNullOrEmpty(docs) && Directory.Exists(docs) && docs != casa)
            yield return ("Documentos", docs);
    }

    // ------------------------------------------------------------------ navegação

    private void IrParaCampo()
    {
        string texto = campoCaminho.text.Trim().Trim('"');
        if (File.Exists(texto) && texto.EndsWith(extensao, StringComparison.OrdinalIgnoreCase))
        {
            Escolher(texto);
            return;
        }
        IrPara(texto);
    }

    private void Subir()
    {
        if (string.IsNullOrEmpty(pastaAtual)) return;
        var pai = Directory.GetParent(pastaAtual);
        if (pai != null) IrPara(pai.FullName);
        else MostrarUnidades();
    }

    private void IrPara(string pasta)
    {
        if (string.IsNullOrEmpty(pasta) || !Directory.Exists(pasta))
        {
            textoStatus.text = "Pasta não encontrada.";
            return;
        }

        string[] pastas, arquivos;
        try
        {
            pastas = Directory.GetDirectories(pasta);
            arquivos = Directory.GetFiles(pasta);
        }
        catch (Exception e)
        {
            textoStatus.text = e is UnauthorizedAccessException ? "Sem permissão para abrir esta pasta." : e.Message;
            return;
        }

        pastaAtual = pasta;
        campoCaminho.SetTextWithoutNotify(pasta);
        UIFabrica.Limpar(conteudo);

        Array.Sort(pastas, StringComparer.OrdinalIgnoreCase);
        Array.Sort(arquivos, StringComparer.OrdinalIgnoreCase);

        int itens = 0, encontrados = 0;
        foreach (var p in pastas)
        {
            string nome = Path.GetFileName(p);
            if (nome.StartsWith(".")) continue; // ocultas
            if (itens++ >= MaxItens) break;
            string alvo = p;
            Item($"<color=#F2C94C>[pasta]</color>  {nome}", () => IrPara(alvo), UIFabrica.CorLinha);
        }

        foreach (var a in arquivos)
        {
            if (!a.EndsWith(extensao, StringComparison.OrdinalIgnoreCase)) continue;
            if (itens++ >= MaxItens) break;
            encontrados++;
            string alvo = a;
            string tamanho = FormatarTamanho(new FileInfo(a).Length);
            Item($"{Path.GetFileName(a)}   <color=#BBC6D6><size=20>{tamanho}</size></color>", () => Escolher(alvo),
                 new Color(0.16f, 0.30f, 0.22f, 1f));
        }

        textoStatus.text = encontrados == 0
            ? $"Nenhum arquivo {extensao} nesta pasta."
            : $"{encontrados} arquivo(s) {extensao}. Clique para escolher.";
    }

    private void MostrarUnidades()
    {
        UIFabrica.Limpar(conteudo);
        pastaAtual = null;
        campoCaminho.SetTextWithoutNotify("");
        foreach (var unidade in Directory.GetLogicalDrives())
        {
            string alvo = unidade;
            Item($"<color=#F2C94C>[unidade]</color>  {unidade}", () => IrPara(alvo), UIFabrica.CorLinha);
        }
        textoStatus.text = "Escolha uma unidade.";
    }

    private void Item(string texto, Action aoClicar, Color cor)
    {
        var b = UIFabrica.CriarBotao(conteudo, texto, aoClicar, cor, 0, 48, 22);
        var t = b.GetComponentInChildren<TMP_Text>();
        t.alignment = TextAlignmentOptions.MidlineLeft;
        t.margin = new Vector4(12, 0, 12, 0);
    }

    private void Escolher(string caminho)
    {
        var callback = aoEscolher;
        Destroy(gameObject);
        callback?.Invoke(caminho);
    }

    private static string FormatarTamanho(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        if (bytes < 1024 * 1024) return $"{bytes / 1024f:0.#} KB";
        return $"{bytes / (1024f * 1024f):0.#} MB";
    }
}
