using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Papel do objeto na cena personalizada.</summary>
public enum PapelObjeto
{
    /// <summary>Conta como animal: aparece/some conforme os dedos (no máximo 10 na cena).</summary>
    Animal = 0,
    /// <summary>Fica sempre visível, parado (árvore, pedra, casinha...).</summary>
    Decoracao = 1
}

/// <summary>Um modelo GLB colocado na cena.</summary>
[Serializable]
public class DadosObjeto
{
    public string id;
    [Tooltip("Nome do arquivo dentro da pasta de modelos (cópia feita na importação).")]
    public string arquivoModelo;
    [Tooltip("Nome original do arquivo, só para exibir.")]
    public string nomeModelo;

    public PapelObjeto papel = PapelObjeto.Animal;
    public TipoMovimento movimento = TipoMovimento.Flutuar;
    [Tooltip("Nome do clipe de animação escolhido. Vazio = primeiro clipe.")]
    public string animacao = "";
    public float ajusteFrente;

    public Vector3 posicao;
    public Vector3 rotacao;
    public float escala = 1f;

    public DadosObjeto Clonar()
    {
        var copia = (DadosObjeto)MemberwiseClone();
        copia.id = NovoId();
        return copia;
    }

    public static string NovoId() => Guid.NewGuid().ToString("N");
}

/// <summary>Uma cena criada pelo usuário. Salva em JSON (um arquivo por cena).</summary>
[Serializable]
public class DadosCena
{
    public int versao = 1;
    public string id;
    public string nome;
    [Tooltip("Nome da cena Unity usada como ambiente (Aquario, Jardin ou Cerrado).")]
    public string cenaBase;
    public long criadaEm;
    public long modificadaEm;
    public List<DadosObjeto> objetos = new List<DadosObjeto>();

    public int ContarAnimais()
    {
        int n = 0;
        foreach (var o in objetos)
            if (o.papel == PapelObjeto.Animal) n++;
        return n;
    }

    public DateTime DataModificacao => new DateTime(modificadaEm, DateTimeKind.Local);
}

/// <summary>As cenas que já vêm com o jogo.</summary>
public static class CenasFixas
{
    public const string CenaMenu = "MenuPrincipal";
    public const int MaxAnimais = 10;

    public readonly struct Info
    {
        public readonly string titulo;
        public readonly string cena;
        public readonly string descricao;

        public Info(string titulo, string cena, string descricao)
        {
            this.titulo = titulo;
            this.cena = cena;
            this.descricao = descricao;
        }
    }

    public static readonly Info[] Todas =
    {
        new Info("Aquário", "Aquario", "Recife com peixes-palhaço"),
        new Info("Jardim", "Jardin", "Jardim de flores com abelhas"),
        new Info("Cerrado", "Cerrado", "Cerrado com araras"),
    };

    public static string Titulo(string cenaUnity)
    {
        foreach (var i in Todas)
            if (i.cena == cenaUnity) return i.titulo;
        return cenaUnity;
    }
}
