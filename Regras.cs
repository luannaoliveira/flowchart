// Regras de reconhecimento (regras.json): procura ao lado do exe; se não houver, usa a cópia embutida.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Web.Script.Serialization;

namespace OsmFluxos
{
    public class Regras
    {
        readonly Dictionary<string, object> raiz;
        public string Origem { get; private set; }

        Regras(Dictionary<string, object> r, string origem) { raiz = r; Origem = origem; }

        public static string PastaApp
        {
            get { return Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location); }
        }

        public static string LerRecurso(string nome)
        {
            var asm = Assembly.GetExecutingAssembly();
            string completo = asm.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith(nome));
            if (completo == null) return null;
            using (var s = asm.GetManifestResourceStream(completo))
            using (var r = new StreamReader(s, System.Text.Encoding.UTF8))
                return r.ReadToEnd();
        }

        public static Regras Carregar(string caminho = null)
        {
            string texto = null, origem = null;
            foreach (var c in new[] { caminho, Path.Combine(PastaApp, "regras.json") })
            {
                if (c != null && File.Exists(c)) { texto = File.ReadAllText(c, System.Text.Encoding.UTF8); origem = c; break; }
            }
            if (texto == null) { texto = LerRecurso("regras.json"); origem = "(embutido no exe)"; }
            var js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            return new Regras((Dictionary<string, object>)js.DeserializeObject(texto), origem);
        }

        public static string RegrasPadrao() { return LerRecurso("regras.json"); }

        object Valor(string secao, string chave)
        {
            object s;
            if (!raiz.TryGetValue(secao, out s)) return null;
            var d = s as Dictionary<string, object>;
            object v;
            return d != null && d.TryGetValue(chave, out v) ? v : null;
        }

        public List<string> Lista(string secao, string chave, params string[] padrao)
        {
            var v = Valor(secao, chave) as IEnumerable;
            if (v == null || v is string) return padrao.ToList();
            return v.Cast<object>().Select(x => Convert.ToString(x)).ToList();
        }

        public List<string> ListaBaixo(string secao, string chave, params string[] padrao)
        {
            return Lista(secao, chave, padrao).Select(x => x.ToLowerInvariant()).ToList();
        }

        public List<string[]> Pares(string secao, string chave)
        {
            var v = Valor(secao, chave) as IEnumerable;
            var saida = new List<string[]>();
            if (v == null) return saida;
            foreach (var item in v)
            {
                var par = (item as IEnumerable).Cast<object>().Select(x => Convert.ToString(x)).ToArray();
                if (par.Length >= 2) saida.Add(new[] { par[0].ToLowerInvariant(), par[1] });
            }
            return saida;
        }

        public Dictionary<string, string> Mapa(string secao, string chave)
        {
            var d = Valor(secao, chave) as Dictionary<string, object>;
            var saida = new Dictionary<string, string>();
            if (d != null) foreach (var kv in d) saida[kv.Key.ToLowerInvariant()] = Convert.ToString(kv.Value);
            return saida;
        }

        public bool Booleano(string secao, string chave, bool padrao)
        {
            var v = Valor(secao, chave);
            return v is bool ? (bool)v : padrao;
        }
    }
}
