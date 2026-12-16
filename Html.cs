// Desenhos -> uma página HTML única (sem internet): lista, busca, zoom, detalhes e navegação por clique.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;

namespace OsmFluxos
{
    public static class Html
    {
        static Dictionary<string, string> Det(Detalhes d)
        {
            var r = new Dictionary<string, string>();
            if (d != null) foreach (var kv in d) if (!r.ContainsKey(kv.Key)) r[kv.Key] = kv.Value;
            return r;
        }

        public static void Gerar(List<Desenho> desenhos, string caminho, string titulo, string subtitulo, List<string> avisos, string inicial, object sim = null, List<string> versoes = null, object comparacao = null, object historico = null)
        {
            var visoes = new List<object>();
            var indice = new List<object>();
            foreach (var d in desenhos)
            {
                var v = d.Visao;
                var nos = new Dictionary<string, object>();
                foreach (var g in d.Grupos.Values)
                {
                    nos[g.Id] = new Dictionary<string, object> { { "r", g.Rotulo }, { "t", g.SemSelo ? "Fulfillment mode" : g.Externo ? "Function de outro pattern" : "Function · passo " + g.Passo }, { "cor", g.Externo ? "#8a94a3" : "#7500C0" }, { "d", Det(g.Detalhes) }, { "l", g.Link } };
                    indice.Add(new Dictionary<string, object> { { "r", g.Rotulo }, { "v", v.Id }, { "i", g.Id }, { "t", g.SemSelo ? "Fulfillment mode" : "Function" } });
                }
                foreach (var n in d.Nos.Values)
                {
                    var e = Estilos.De(n.Tipo);
                    nos[n.Id] = new Dictionary<string, object> { { "r", n.Rotulo }, { "t", e.Nome }, { "cor", e.Borda }, { "d", Det(n.Detalhes) }, { "l", n.Link } };
                    if (!n.Id.EndsWith("__inicio__") && n.Tipo != "inicio")
                        indice.Add(new Dictionary<string, object> { { "r", n.Rotulo }, { "v", v.Id }, { "i", n.Id }, { "t", e.Nome } });
                }
                int qtd = d.Grupos.Count > 0 && d.Grupos.Values.All(x => x.SemSelo) ? d.Nos.Count
                        : d.Grupos.Count > 0 ? d.Grupos.Values.Count(x => !x.Externo) : d.Nos.Values.Count(n => !n.Id.EndsWith("__inicio__"));
                visoes.Add(new Dictionary<string, object>
                {
                    { "id", v.Id }, { "titulo", v.Titulo }, { "grupo", v.Grupo }, { "descricao", v.Descricao ?? "" }, { "qtd", qtd },
                    { "svg", Svg.Gerar(d, true) }, { "nos", nos },
                    { "arestas", d.Arestas.Select(a => new[] { a.Origem, a.Destino, a.Rotulo ?? "" }).ToList() }
                });
            }
            var js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 1000 };
            string dados = js.Serialize(new Dictionary<string, object> { { "visoes", visoes }, { "indice", indice }, { "avisos", avisos }, { "inicial", inicial }, { "sim", sim }, { "versoes", versoes ?? new List<string>() }, { "comparacao", comparacao }, { "historico", historico } });
            dados = dados.Replace("</", "<\\/");
            string pagina = Regras.LerRecurso("pagina.html")
                .Replace("__TITULO__", WebUtility.HtmlEncode(titulo))
                .Replace("__SUBTITULO__", WebUtility.HtmlEncode(subtitulo))
                .Replace("__DADOS__", dados);
            File.WriteAllText(caminho, pagina, new UTF8Encoding(false));
        }
    }
}
