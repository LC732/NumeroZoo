using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

/// <summary>
/// CRUD das cenas personalizadas no disco.
///
/// Estrutura (dentro de Application.persistentDataPath):
///   CenasPersonalizadas/
///     cenas/<id>.json      uma cena por arquivo
///     modelos/<hash>.glb   cópia dos GLB importados (o mesmo arquivo é guardado uma vez só)
///
/// No Linux isso fica em ~/.config/unity3d/<Empresa>/<Produto>/,
/// no Windows em %USERPROFILE%\AppData\LocalLow\<Empresa>\<Produto>\.
/// </summary>
public static class RepositorioCenas
{
    public const int TamanhoMaximoNome = 40;

    public static string PastaRaiz => Path.Combine(Application.persistentDataPath, "CenasPersonalizadas");
    public static string PastaCenas => Path.Combine(PastaRaiz, "cenas");
    public static string PastaModelos => Path.Combine(PastaRaiz, "modelos");

    // ------------------------------------------------------------------ leitura

    /// <summary>Todas as cenas salvas, da mais antiga para a mais nova.</summary>
    public static List<DadosCena> Listar()
    {
        GarantirPastas();
        var lista = new List<DadosCena>();

        foreach (var arquivo in Directory.GetFiles(PastaCenas, "*.json"))
        {
            var cena = LerArquivo(arquivo);
            if (cena != null) lista.Add(cena);
        }

        lista.Sort((a, b) => a.criadaEm.CompareTo(b.criadaEm));
        return lista;
    }

    public static DadosCena Carregar(string id)
    {
        string caminho = CaminhoCena(id);
        return File.Exists(caminho) ? LerArquivo(caminho) : null;
    }

    // ------------------------------------------------------------------ escrita

    public static DadosCena Criar(string nome, string cenaBase, string ambiente = "")
    {
        long agora = DateTime.Now.Ticks;
        var cena = new DadosCena
        {
            id = DadosObjeto.NovoId(),
            nome = NomeUnico(LimparNome(nome)),
            cenaBase = cenaBase,
            ambiente = ambiente ?? "",
            criadaEm = agora,
            modificadaEm = agora
        };
        Salvar(cena);
        return cena;
    }

    public static void Salvar(DadosCena cena)
    {
        if (cena == null) throw new ArgumentNullException(nameof(cena));
        GarantirPastas();

        cena.modificadaEm = DateTime.Now.Ticks;
        string json = JsonUtility.ToJson(cena, true);

        // Escreve em arquivo temporário e depois troca, para não corromper se o jogo fechar no meio.
        string destino = CaminhoCena(cena.id);
        string temporario = destino + ".tmp";
        File.WriteAllText(temporario, json, Encoding.UTF8);
        File.Copy(temporario, destino, true);
        File.Delete(temporario);
    }

    public static void Renomear(string id, string novoNome)
    {
        var cena = Carregar(id);
        if (cena == null) return;
        cena.nome = NomeUnico(LimparNome(novoNome), id);
        Salvar(cena);
    }

    public static DadosCena Duplicar(string id)
    {
        var original = Carregar(id);
        if (original == null) return null;

        // Cópia profunda via JSON
        var copia = JsonUtility.FromJson<DadosCena>(JsonUtility.ToJson(original));
        copia.id = DadosObjeto.NovoId();
        copia.nome = NomeUnico(original.nome + " (cópia)");
        copia.criadaEm = DateTime.Now.Ticks;
        foreach (var o in copia.objetos) o.id = DadosObjeto.NovoId();

        Salvar(copia);
        return copia;
    }

    public static void Apagar(string id)
    {
        string caminho = CaminhoCena(id);
        if (File.Exists(caminho)) File.Delete(caminho);
        LimparModelosOrfaos();
    }

    // ------------------------------------------------------------------ modelos

    public static string CaminhoModelo(string arquivoModelo) => Path.Combine(PastaModelos, arquivoModelo);

    public static bool ModeloExiste(string arquivoModelo) =>
        !string.IsNullOrEmpty(arquivoModelo) && File.Exists(CaminhoModelo(arquivoModelo));

    /// <summary>
    /// Copia o GLB escolhido para a pasta do jogo e devolve o nome da cópia.
    /// Assim a cena continua funcionando mesmo se o arquivo original for movido ou apagado.
    /// Lança exceção com mensagem amigável se o arquivo não for um GLB válido.
    /// </summary>
    public static string ImportarModelo(string caminhoOrigem)
    {
        if (string.IsNullOrEmpty(caminhoOrigem) || !File.Exists(caminhoOrigem))
            throw new IOException("Arquivo não encontrado.");

        if (!EhGlb(caminhoOrigem))
            throw new IOException("O arquivo escolhido não é um .glb válido.");

        GarantirPastas();
        string nome = CalcularHash(caminhoOrigem) + ".glb";
        string destino = CaminhoModelo(nome);

        if (!File.Exists(destino))
            File.Copy(caminhoOrigem, destino);

        return nome;
    }

    /// <summary>
    /// Apaga da pasta de modelos os GLB que nenhuma cena usa mais.
    /// "protegidos" são arquivos em uso por uma edição ainda não salva.
    /// </summary>
    public static int LimparModelosOrfaos(IEnumerable<string> protegidos = null)
    {
        GarantirPastas();
        var emUso = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var cena in Listar())
            foreach (var o in cena.objetos)
                if (!string.IsNullOrEmpty(o.arquivoModelo)) emUso.Add(o.arquivoModelo);

        if (protegidos != null)
            foreach (var p in protegidos) emUso.Add(p);

        int apagados = 0;
        foreach (var arquivo in Directory.GetFiles(PastaModelos, "*.glb"))
        {
            if (emUso.Contains(Path.GetFileName(arquivo))) continue;
            try { File.Delete(arquivo); apagados++; }
            catch (Exception e) { Debug.LogWarning($"Não foi possível apagar {arquivo}: {e.Message}"); }
        }
        return apagados;
    }

    // ------------------------------------------------------------------ nomes

    public static string LimparNome(string nome)
    {
        nome = (nome ?? "").Trim();
        if (nome.Length == 0) nome = "Nova cena";
        if (nome.Length > TamanhoMaximoNome) nome = nome.Substring(0, TamanhoMaximoNome).Trim();
        return nome;
    }

    /// <summary>Acrescenta " 2", " 3"... se já existir outra cena com o mesmo nome.</summary>
    public static string NomeUnico(string desejado, string ignorarId = null)
    {
        var existentes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var c in Listar())
            if (c.id != ignorarId) existentes.Add(c.nome);

        if (!existentes.Contains(desejado)) return desejado;
        for (int i = 2; ; i++)
        {
            string candidato = $"{desejado} {i}";
            if (!existentes.Contains(candidato)) return candidato;
        }
    }

    public static string SugerirNome() => NomeUnico("Minha cena");

    // ------------------------------------------------------------------ interno

    private static string CaminhoCena(string id) => Path.Combine(PastaCenas, id + ".json");

    private static void GarantirPastas()
    {
        Directory.CreateDirectory(PastaCenas);
        Directory.CreateDirectory(PastaModelos);
    }

    private static DadosCena LerArquivo(string caminho)
    {
        try
        {
            var cena = JsonUtility.FromJson<DadosCena>(File.ReadAllText(caminho, Encoding.UTF8));
            if (cena == null || string.IsNullOrEmpty(cena.id)) return null;
            if (cena.objetos == null) cena.objetos = new List<DadosObjeto>();
            return cena;
        }
        catch (Exception e)
        {
            Debug.LogWarning($"Cena inválida ignorada ({caminho}): {e.Message}");
            return null;
        }
    }

    /// <summary>Todo GLB começa com os bytes "glTF".</summary>
    private static bool EhGlb(string caminho)
    {
        try
        {
            using var fs = File.OpenRead(caminho);
            var cabecalho = new byte[4];
            return fs.Read(cabecalho, 0, 4) == 4
                && cabecalho[0] == (byte)'g' && cabecalho[1] == (byte)'l'
                && cabecalho[2] == (byte)'T' && cabecalho[3] == (byte)'F';
        }
        catch { return false; }
    }

    private static string CalcularHash(string caminho)
    {
        using var sha = SHA1.Create();
        using var fs = File.OpenRead(caminho);
        var hash = sha.ComputeHash(fs);
        var sb = new StringBuilder(40);
        foreach (var b in hash) sb.Append(b.ToString("x2"));
        return sb.ToString(0, 20);
    }
}
