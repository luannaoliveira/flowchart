// Cores e formas por tipo de nó, usadas por todas as saídas.
using System.Collections.Generic;
using System.Linq;

namespace OsmFluxos
{
    public class Estilo
    {
        public string Nome, Forma, Fundo, Borda, Texto;
        public Estilo(string nome, string forma, string fundo, string borda, string texto)
        { Nome = nome; Forma = forma; Fundo = fundo; Borda = borda; Texto = texto; }
    }

    public static class Estilos
    {
        public const string Roxo = "#A100FF", RoxoEsc = "#7500C0", Texto = "#1b1f24", TextoSuave = "#5b6470";
        public const string Seta = "#5b6470", SetaVolta = "#c2410c", Fonte = "'Segoe UI', Arial, Helvetica, sans-serif";
        public const string GrupoFundo = "#fcf9ff", GrupoBorda = "#7500C0", GrupoCabecalho = "#f3e8ff", GrupoSelo = "#7500C0";
        public const string ExtFundo = "#f6f7f9", ExtBorda = "#8a94a3", ExtCabecalho = "#eef0f3";

        // forma: retangulo | arredondado | pilula | losango | duplo
        static readonly Dictionary<string, Estilo> tipos = new Dictionary<string, Estilo>
        {
            { "inicio",        new Estilo("Início", "pilula", "#1b1f24", "#1b1f24", "#ffffff") },
            { "fim",           new Estilo("Fim", "pilula", "#1b1f24", "#1b1f24", "#ffffff") },
            { "tarefa",        new Estilo("Task", "retangulo", "#ffffff", "#8a94a3", Texto) },
            { "manual",        new Estilo("Task manual", "retangulo", "#e8f1fd", "#2f6fca", Texto) },
            { "automacao",     new Estilo("Automação", "retangulo", "#f3e8ff", Roxo, Texto) },
            { "regra",         new Estilo("Regra / decisão", "losango", "#fff6dd", "#c58a00", Texto) },
            { "espera",        new Estilo("Espera (delay)", "arredondado", "#fff1e6", "#d9731a", Texto) },
            { "subprocesso",   new Estilo("Subprocess", "duplo", "#e9f7ef", "#1f8a4c", Texto) },
            { "juncao",        new Estilo("Junção", "losango", "#eef0f3", "#5b6470", Texto) },
            { "divisao",       new Estilo("Divisão", "losango", "#eef0f3", "#5b6470", Texto) },
            { "funcao",        new Estilo("Function", "arredondado", "#f3e8ff", "#7500C0", Texto) },
            { "sistema",       new Estilo("Target system", "arredondado", "#e8f1fd", "#2f6fca", Texto) },
            { "granularidade", new Estilo("Granularity", "arredondado", "#eef0f3", "#5b6470", Texto) },
            { "produto",       new Estilo("Produto", "arredondado", "#fff6dd", "#c58a00", Texto) },
            { "fluxo",         new Estilo("Fluxo (process)", "arredondado", "#ffffff", "#b98ae8", Texto) },
            { "modo",          new Estilo("Fulfillment mode", "pilula", "#7500C0", "#7500C0", "#ffffff") },
            { "externo_item",  new Estilo("Function de outro pattern", "arredondado", "#ffffff", "#b8bec8", Texto) },
            { "padrao_item",   new Estilo("Fulfillment pattern", "arredondado", "#e9f7ef", "#1f8a4c", Texto) },
            { "padrao",        new Estilo("Fulfillment pattern", "retangulo", "#e9f7ef", "#1f8a4c", Texto) },
            { "processo",      new Estilo("Process", "duplo", "#ffffff", "#1f8a4c", Texto) },
        };

        public static Estilo De(string tipo)
        {
            Estilo e;
            return tipo != null && tipos.TryGetValue(tipo, out e) ? e : tipos["tarefa"];
        }

        public static bool Conhecido(string tipo) { return tipo != null && tipos.ContainsKey(tipo); }

        public static bool Esquerda(string tipo) { return tipo == "fluxo" || tipo == "padrao_item" || tipo == "externo_item"; }

        public static bool Negrito(string tipo) { return tipo == "inicio" || tipo == "fim" || tipo == "padrao" || tipo == "produto"; }

        public static List<string> TiposUsados(Desenho d)
        {
            var vistos = new List<string>();
            if (d.Grupos.Values.Any(g => !g.SemSelo)) vistos.Add("funcao");
            if (d.Grupos.Values.Any(g => g.SemSelo)) vistos.Add("modo");
            foreach (var n in d.Nos.Values)
            {
                string t = Conhecido(n.Tipo) ? n.Tipo : "tarefa";
                if (!vistos.Contains(t)) vistos.Add(t);
            }
            return vistos;
        }

        public const double Topo = 56, AlturaLegenda = 44;

        public static double LarguraTotal(Desenho d)
        {
            var tipos = TiposUsados(d);
            return new[] { d.Largura, 420, 40 + tipos.Sum(t => De(t).Nome.Length * 7 + 44), (d.Visao.Descricao ?? "").Length * 6.8 + 60, (d.Rodape ?? "").Length * 6.4 + 60 }.Max();
        }

        public const double AlturaRodape = 22;
        public static double AlturaTotal(Desenho d) { return d.Altura + Topo + AlturaLegenda + (string.IsNullOrEmpty(d.Rodape) ? 0 : AlturaRodape); }
    }
}
