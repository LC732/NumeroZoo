using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

/// <summary>
/// Menu "NumeroZoo > Configurar cenas personalizadas".
///
/// Faz automaticamente a integração das cenas personalizadas:
///  1. Em cada cena com um manager antigo (ParrotManager, ou qualquer script do projeto que tenha
///     SetQuantidade(int) e um container com os animais):
///       - adiciona GerenciadorCriaturas no mesmo objeto, copiando container, texto e partícula;
///       - remove os componentes antigos dos animais (Parrot etc.) e coloca Criatura no lugar.
///  2. Na MenuPrincipal, cria o objeto MenuCenas e liga os botões antigos dos biomas
///     em "Esconder Enquanto Aberto".
///  3. Reescreve o manager antigo como um "repassador" com o MESMO nome de classe: quem já chamava
///     parrotManager.SetQuantidade(n) continua funcionando, sem mexer em mais nenhum script.
///     O código original vai para a pasta BackupMigracao/ (na raiz do projeto, fora de Assets).
///
/// Antes de mudar qualquer coisa mostra um resumo e pede confirmação. Pode ser rodado de novo:
/// o que já foi migrado é ignorado.
/// </summary>
public static class MigradorCenasPersonalizadas
{
    private const string MarcaRepassador = "[NumeroZoo:repassador]";
    private static readonly string[] NomesBotoesBiomas = { "aquario", "jardim", "jardin", "cerrado" };

    private class ManagerAntigo
    {
        public MonoBehaviour componente;
        public MonoScript script;
        public Transform container;
        public TMP_Text texto;
        public ParticleSystem particula;
        public readonly List<MonoBehaviour> criaturasAntigas = new List<MonoBehaviour>();
        public string TiposCriatura => string.Join(", ", criaturasAntigas.Select(c => c.GetType().Name).Distinct());
    }

    [MenuItem("NumeroZoo/Configurar cenas personalizadas")]
    private static void Executar()
    {
        if (EditorApplication.isPlaying)
        {
            EditorUtility.DisplayDialog("NumeroZoo", "Sair do Play Mode antes de rodar a configuração.", "OK");
            return;
        }
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        var setupOriginal = EditorSceneManager.GetSceneManagerSetup();
        var cenas = ListarCenas();
        string cenaMenu = null;
        var scripts = new HashSet<MonoScript>();
        var resumo = new StringBuilder();
        int managers = 0;

        // ---------------- fase 1: só analisa
        try
        {
            foreach (var caminho in cenas)
            {
                var cena = EditorSceneManager.OpenScene(caminho, OpenSceneMode.Single);
                if (cena.name == CenasFixas.CenaMenu)
                {
                    cenaMenu = caminho;
                    continue;
                }

                foreach (var m in AcharManagers())
                {
                    managers++;
                    scripts.Add(m.script);
                    resumo.AppendLine($"• {cena.name}: {m.componente.GetType().Name} → GerenciadorCriaturas " +
                                      $"({m.container.childCount} animais em \"{m.container.name}\"" +
                                      (m.criaturasAntigas.Count > 0 ? $", remove {m.criaturasAntigas.Count}× {m.TiposCriatura}" : "") +
                                      (m.particula != null ? ", partícula copiada" : "") +
                                      (m.texto != null ? ", texto copiado" : ", SEM texto") + ")");
                }
            }
        }
        catch (Exception e)
        {
            Restaurar(setupOriginal);
            Debug.LogException(e);
            EditorUtility.DisplayDialog("NumeroZoo", "Erro ao analisar as cenas:\n" + e.Message, "OK");
            return;
        }

        if (cenaMenu != null) resumo.AppendLine($"• {CenasFixas.CenaMenu}: adiciona o MenuCenas (se ainda não existir)");
        else resumo.AppendLine($"• Cena {CenasFixas.CenaMenu} não encontrada: o menu precisa ser colocado à mão");

        if (scripts.Count > 0)
        {
            resumo.AppendLine();
            resumo.AppendLine("Scripts reescritos como repassadores (original salvo em BackupMigracao/):");
            foreach (var s in scripts) resumo.AppendLine("   " + AssetDatabase.GetAssetPath(s));
        }

        if (managers == 0 && cenaMenu == null)
        {
            Restaurar(setupOriginal);
            EditorUtility.DisplayDialog("NumeroZoo", "Nada para configurar: nenhum manager antigo encontrado.", "OK");
            return;
        }

        if (!EditorUtility.DisplayDialog("Configurar cenas personalizadas",
                "Mudanças que serão feitas:\n\n" + resumo, "Aplicar", "Cancelar"))
        {
            Restaurar(setupOriginal);
            return;
        }

        // ---------------- fase 2: aplica
        var relatorio = new StringBuilder();
        try
        {
            foreach (var caminho in cenas)
            {
                if (caminho == cenaMenu) continue;
                var cena = EditorSceneManager.OpenScene(caminho, OpenSceneMode.Single);
                var encontrados = AcharManagers();
                if (encontrados.Count == 0) continue;

                foreach (var m in encontrados) Aplicar(m);
                EditorSceneManager.SaveScene(cena);
                relatorio.AppendLine($"✓ {cena.name}: {encontrados.Count} manager(s) migrado(s)");
            }

            if (cenaMenu != null)
            {
                var cena = EditorSceneManager.OpenScene(cenaMenu, OpenSceneMode.Single);
                relatorio.AppendLine($"✓ {cena.name}: {ConfigurarMenu()}");
                EditorSceneManager.SaveScene(cena);
            }
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            relatorio.AppendLine("✗ Erro: " + e.Message);
        }

        Restaurar(setupOriginal);

        foreach (var s in scripts)
        {
            try { relatorio.AppendLine($"✓ {ReescreverComoRepassador(s)} virou repassador"); }
            catch (Exception e) { relatorio.AppendLine($"✗ {AssetDatabase.GetAssetPath(s)}: {e.Message}"); }
        }

        AssetDatabase.Refresh(); // recompila

        relatorio.AppendLine();
        relatorio.AppendLine("Se aparecer erro de compilação em outro script, ele usava algo do manager antigo " +
                             "além de SetQuantidade: o código original está em BackupMigracao/.");
        Debug.Log("[NumeroZoo] Configuração concluída:\n" + relatorio);
        EditorUtility.DisplayDialog("NumeroZoo", relatorio.ToString(), "OK");
    }

    // ------------------------------------------------------------------ análise

    private static List<string> ListarCenas()
    {
        var todas = AssetDatabase.FindAssets("t:Scene")
            .Select(AssetDatabase.GUIDToAssetPath)
            .Where(p => p.StartsWith("Assets/") && !p.StartsWith("Assets/ThirdParty"))
            .ToList();

        var doProjeto = todas.Where(p => p.StartsWith("Assets/_Project/")).ToList();
        return doProjeto.Count > 0 ? doProjeto : todas;
    }

    private static List<ManagerAntigo> AcharManagers()
    {
        var lista = new List<ManagerAntigo>();

        foreach (var mb in Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (mb == null || mb is GerenciadorCriaturas) continue;

            var tipo = mb.GetType();
            var metodo = tipo.GetMethod("SetQuantidade", BindingFlags.Public | BindingFlags.Instance,
                                        null, new[] { typeof(int) }, null);
            if (metodo == null) continue;

            var script = MonoScript.FromMonoBehaviour(mb);
            string caminho = script != null ? AssetDatabase.GetAssetPath(script) : "";
            if (!caminho.StartsWith("Assets/") || caminho.StartsWith("Assets/ThirdParty")) continue;
            if (File.ReadAllText(caminho).Contains(MarcaRepassador)) continue; // já migrado

            var m = new ManagerAntigo { componente = mb, script = script };
            LerReferencias(m);

            // Só conta como manager de animais se tiver um container com filhos.
            // (Evita reescrever, por exemplo, um controlador que só repassa a quantidade.)
            if (m.container == null || m.container.childCount == 0) continue;
            lista.Add(m);
        }
        return lista;
    }

    private static void LerReferencias(ManagerAntigo m)
    {
        var tipo = m.componente.GetType();
        var tiposCriatura = new HashSet<Type>();
        MonoBehaviour primeiroDoArray = null;
        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        foreach (var f in tipo.GetFields(flags))
        {
            Type elem = null;
            if (f.FieldType.IsArray) elem = f.FieldType.GetElementType();
            else if (f.FieldType.IsGenericType && f.FieldType.GetGenericTypeDefinition() == typeof(List<>))
                elem = f.FieldType.GetGenericArguments()[0];

            object valor = f.GetValue(m.componente);

            if (elem != null && typeof(MonoBehaviour).IsAssignableFrom(elem))
            {
                tiposCriatura.Add(elem);
                if (primeiroDoArray == null && valor is System.Collections.IList l && l.Count > 0)
                    primeiroDoArray = l[0] as MonoBehaviour;
            }

            if (m.texto == null && valor is TMP_Text t && t != null) m.texto = t;

            if (valor is Transform tr && tr != null && tr.childCount > 0 &&
                (m.container == null || f.Name.IndexOf("container", StringComparison.OrdinalIgnoreCase) >= 0))
                m.container = tr;
        }

        // Sem campo de container: usa o pai do primeiro animal do array.
        if (m.container == null && primeiroDoArray != null)
            m.container = primeiroDoArray.transform.parent;

        if (m.container == null) return;

        // ParrotManager → Parrot, BeeManager → Bee...
        string nomeBase = Regex.Replace(tipo.Name, "(Manager|Gerenciador)$", "");

        foreach (Transform filho in m.container)
            foreach (var c in filho.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (c == null || c is Criatura) continue;
                var t = c.GetType();
                if (tiposCriatura.Contains(t) || t.Name == nomeBase) m.criaturasAntigas.Add(c);
            }

        foreach (var c in m.criaturasAntigas)
        {
            foreach (var f in c.GetType().GetFields(flags))
                if (f.GetValue(c) is ParticleSystem p && p != null) { m.particula = p; break; }
            if (m.particula != null) break;
        }
    }

    // ------------------------------------------------------------------ aplicação

    private static void Aplicar(ManagerAntigo m)
    {
        var go = m.componente.gameObject;
        var g = go.GetComponent<GerenciadorCriaturas>();
        if (g == null) g = Undo.AddComponent<GerenciadorCriaturas>(go);

        var so = new SerializedObject(g);
        so.FindProperty("container").objectReferenceValue = m.container;
        if (m.texto is TextMeshProUGUI ugui) so.FindProperty("textoQuantidade").objectReferenceValue = ugui;
        if (m.particula != null) so.FindProperty("particulaPadrao").objectReferenceValue = m.particula;
        so.FindProperty("configPadrao.tipo").enumValueIndex = (int)TipoMovimento.Flutuar;

        // O Parrot antigo forçava animator.speed = 0.2
        if (m.criaturasAntigas.Any(c => c.GetType().Name == "Parrot"))
            so.FindProperty("configPadrao.velocidadeAnimacao").vector2Value = new Vector2(0.2f, 0.2f);
        so.ApplyModifiedProperties();

        foreach (var c in m.criaturasAntigas)
            if (c != null) Undo.DestroyObjectImmediate(c);

        foreach (Transform filho in m.container)
            if (filho.GetComponent<Criatura>() == null) Undo.AddComponent<Criatura>(filho.gameObject);

        EditorSceneManager.MarkSceneDirty(go.scene);
    }

    private static string ConfigurarMenu()
    {
        if (Object.FindFirstObjectByType<MenuCenas>(FindObjectsInactive.Include) != null)
            return "MenuCenas já existia, nada mudou";

        var go = new GameObject("MenuCenas");
        Undo.RegisterCreatedObjectUndo(go, "Criar MenuCenas");
        var menu = go.AddComponent<MenuCenas>();

        var botoes = Object.FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Where(b =>
            {
                var t = b.GetComponentInChildren<TMP_Text>(true);
                return t != null && NomesBotoesBiomas.Contains(Normalizar(t.text));
            })
            .Select(b => b.gameObject)
            .ToList();

        var so = new SerializedObject(menu);
        var lista = so.FindProperty("esconderEnquantoAberto");
        lista.arraySize = botoes.Count;
        for (int i = 0; i < botoes.Count; i++)
            lista.GetArrayElementAtIndex(i).objectReferenceValue = botoes[i];
        so.ApplyModifiedProperties();

        EditorSceneManager.MarkSceneDirty(go.scene);
        return botoes.Count > 0
            ? $"MenuCenas criado; {botoes.Count} botão(ões) antigos ficam escondidos com a lista aberta"
            : "MenuCenas criado (botões antigos dos biomas não encontrados)";
    }

    private static string ReescreverComoRepassador(MonoScript script)
    {
        string caminho = AssetDatabase.GetAssetPath(script);
        string original = File.ReadAllText(caminho);
        var tipo = script.GetClass();
        string nome = tipo != null ? tipo.Name : Path.GetFileNameWithoutExtension(caminho);
        string ns = tipo?.Namespace;

        string pastaBackup = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "BackupMigracao");
        Directory.CreateDirectory(pastaBackup);
        File.WriteAllText(Path.Combine(pastaBackup, Path.GetFileName(caminho) + ".txt"), original);

        string classe =
$@"// {MarcaRepassador}
// Gerado por NumeroZoo > Configurar cenas personalizadas.
// O código original está em BackupMigracao/{Path.GetFileName(caminho)}.txt
// Mantido só para quem ainda chama {nome}.SetQuantidade(n): repassa para o GerenciadorCriaturas do mesmo objeto.
public class {nome} : UnityEngine.MonoBehaviour
{{
    [UnityEngine.SerializeField] private GerenciadorCriaturas gerenciador;

    private void Awake() => Buscar();

    public void SetQuantidade(int quantidade)
    {{
        Buscar();
        if (gerenciador != null) gerenciador.SetQuantidade(quantidade);
    }}

    private void Buscar()
    {{
        if (gerenciador == null) gerenciador = GetComponent<GerenciadorCriaturas>();
    }}
}}
";
        string conteudo = string.IsNullOrEmpty(ns)
            ? classe
            : $"namespace {ns}\n{{\n{classe}}}\n";

        File.WriteAllText(caminho, conteudo);
        return caminho;
    }

    // ------------------------------------------------------------------ utilidades

    private static string Normalizar(string s)
    {
        var sb = new StringBuilder();
        foreach (var ch in (s ?? "").Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark) sb.Append(ch);
        return sb.ToString();
    }

    private static void Restaurar(UnityEditor.SceneManagement.SceneSetup[] setup)
    {
        if (setup != null && setup.Length > 0)
            EditorSceneManager.RestoreSceneManagerSetup(setup);
    }
}
