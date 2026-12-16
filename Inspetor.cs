// Relatório da estrutura dos XML do cartridge: só nomes de elementos e atributos (valores só se pedido).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;

namespace OsmFluxos
{
    public static class Inspetor
    {
        const int LimiteLinhasGrupo = 400;

        class No
        {
            public int Qtd;
            public List<string> Attrs = new List<string>();
            public bool Texto;
            public List<KeyValuePair<string, No>> Filhos = new List<KeyValuePair<string, No>>();
            public Dictionary<string, List<string>> Exemplos = new Dictionary<string, List<string>>();
            public SortedSet<string> Tipos = new SortedSet<string>();

            public No Filho(string nome)
            {
                foreach (var kv in Filhos) if (kv.Key == nome) return kv.Value;
                var n = new No();
                Filhos.Add(new KeyValuePair<string, No>(nome, n));
                return n;
            }
        }

        static void Exemplo(No no, string chave, string valor)
        {
            List<string> l;
            if (!no.Exemplos.TryGetValue(chave, out l)) { l = new List<string>(); no.Exemplos[chave] = l; }
            if (valor.Length > 40) valor = valor.Substring(0, 40);
            if (l.Count < 3 && !l.Contains(valor)) l.Add(valor);
        }

        static void Acumular(No no, XElement el, bool exemplos)
        {
            no.Qtd++;
            foreach (var a in el.Attributes())
            {
                if (a.IsNamespaceDeclaration) continue;
                if (X.EhXsiType(a)) { no.Tipos.Add(a.Value.Split(':').Last()); continue; }
                string nome = a.Name.LocalName;
                if (!no.Attrs.Contains(nome)) no.Attrs.Add(nome);
                if (exemplos) Exemplo(no, "@" + nome, a.Value);
            }
            if (!el.HasElements && !string.IsNullOrWhiteSpace(el.Value))
            {
                no.Texto = true;
                if (exemplos) Exemplo(no, "#texto", el.Value.Trim());
            }
            foreach (var f in el.Elements()) Acumular(no.Filho(f.Name.LocalName), f, exemplos);
        }

        static void Imprimir(string nome, No no, int nivel, List<string> linhas)
        {
            if (linhas.Count > LimiteLinhasGrupo) return;
            string recuo = new string(' ', nivel * 2);
            var sb = new StringBuilder(recuo + "<" + nome + "> x" + no.Qtd);
            if (no.Tipos.Count > 0) sb.Append("  xsi:type=" + string.Join("|", no.Tipos));
            if (no.Attrs.Count > 0) sb.Append("  @" + string.Join(" @", no.Attrs));
            if (no.Texto) sb.Append("  #texto");
            linhas.Add(sb.ToString());
            foreach (var kv in no.Exemplos) linhas.Add(recuo + "    ex " + kv.Key + ": " + string.Join(" | ", kv.Value));
            foreach (var kv in no.Filhos) Imprimir(kv.Key, kv.Value, nivel + 1, linhas);
        }

        public static string GerarRelatorio(List<ArquivoXml> arquivos, List<string> avisos, bool exemplos)
        {
            var grupos = new List<KeyValuePair<string, List<ArquivoXml>>>();
            foreach (var a in arquivos)
            {
                string ultimo = a.Caminho.Split(new[] { "!/" }, StringSplitOptions.None).Last();
                string ext = Path.GetExtension(ultimo).ToLowerInvariant();
                if (ext == "") ext = "(sem extensão)";
                string chave = a.Raiz.Name.LocalName + "\t" + ext;
                var g = grupos.FirstOrDefault(x => x.Key == chave);
                if (g.Value == null) { g = new KeyValuePair<string, List<ArquivoXml>>(chave, new List<ArquivoXml>()); grupos.Add(g); }
                g.Value.Add(a);
            }
            var ordenados = grupos.OrderByDescending(g => g.Value.Count).ToList();
            var linhas = new List<string>
            {
                "RELATÓRIO DE ESTRUTURA - Flowchart",
                exemplos ? "Nomes de elementos e atributos + até 3 exemplos de valor (40 caracteres)."
                         : "Só nomes de elementos e atributos. Nenhum valor do cartridge foi incluído.",
                "\"x5\" = quantas vezes o elemento aparece somando todos os arquivos do grupo.",
                "",
                "Cartridges lidos: " + arquivos.Select(a => a.Cartridge).Distinct().Count() + " | Arquivos XML: " + arquivos.Count + " | Grupos: " + grupos.Count,
                "",
                "== RESUMO DOS GRUPOS (raiz, extensão, qtd de arquivos) =="
            };
            foreach (var g in ordenados)
            {
                var p = g.Key.Split('\t');
                string ns = g.Value[0].Raiz.Name.NamespaceName;
                linhas.Add("<" + p[0] + ">  " + p[1] + "  " + g.Value.Count + " arquivo(s)" + (ns.Length > 0 ? "  ns=" + ns : ""));
            }
            linhas.Add("");
            foreach (var g in ordenados)
            {
                var p = g.Key.Split('\t');
                linhas.Add(new string('=', 70));
                linhas.Add("GRUPO <" + p[0] + "> " + p[1] + " - " + g.Value.Count + " arquivo(s)");
                foreach (var pasta in g.Value.Select(a => a.Caminho.Contains("/") ? a.Caminho.Substring(0, a.Caminho.LastIndexOf('/')) : "(raiz)")
                                              .GroupBy(x => x).Take(8))
                    linhas.Add("  pasta: " + pasta.Key + "  (" + pasta.Count() + ")");
                var no = new No();
                foreach (var a in g.Value) Acumular(no, a.Raiz, exemplos);
                var sub = new List<string>();
                Imprimir(p[0], no, 1, sub);
                if (sub.Count > LimiteLinhasGrupo) { sub = sub.Take(LimiteLinhasGrupo).ToList(); sub.Add("  ... (cortado)"); }
                linhas.AddRange(sub);
                linhas.Add("");
            }
            if (avisos.Count > 0)
            {
                linhas.Add("== AVISOS DE LEITURA ==");
                linhas.AddRange(avisos.Take(100).Select(a => "  " + a));
            }
            return string.Join(Environment.NewLine, linhas);
        }
    }
}
