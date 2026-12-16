// Compara duas versões do cartridge (.par anterior x atual): o que mudou em cada process
// (tasks, ligações, filas, definição das tasks, automações e XQuery) e na orquestração.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace OsmFluxos
{
    /// Diff de linhas (LCS) com trechos de contexto, no formato [op, texto]:
    /// " " contexto, "-" removida, "+" adicionada, "@" salto entre trechos.
    public static class Diferenca
    {
        static string[] Quebrar(string t)
        {
            if (string.IsNullOrEmpty(t)) return new string[0];
            return t.Replace("\r\n", "\n").Replace('\r', '\n').TrimEnd('\n').Split('\n');
        }

        static string Cortar(string s) { return s.Length > 400 ? s.Substring(0, 400) + " …" : s; }

        public static List<string[]> Linhas(string antes, string depois, int contexto, int maximo)
        {
            var a = Quebrar(antes);
            var b = Quebrar(depois);
            var ops = new List<KeyValuePair<char, string>>();
            int ini = 0;
            while (ini < a.Length && ini < b.Length && a[ini] == b[ini]) ini++;
            int fa = a.Length, fb = b.Length;
            while (fa > ini && fb > ini && a[fa - 1] == b[fb - 1]) { fa--; fb--; }
            for (int i = 0; i < ini; i++) ops.Add(new KeyValuePair<char, string>(' ', a[i]));
            int n = fa - ini, m = fb - ini;
            if ((long)n * m <= 4000000L)
            {
                var dp = new int[n + 1, m + 1];
                for (int i = n - 1; i >= 0; i--)
                    for (int j = m - 1; j >= 0; j--)
                        dp[i, j] = a[ini + i] == b[ini + j] ? dp[i + 1, j + 1] + 1 : Math.Max(dp[i + 1, j], dp[i, j + 1]);
                int x = 0, y = 0;
                while (x < n || y < m)
                {
                    if (x < n && y < m && a[ini + x] == b[ini + y]) { ops.Add(new KeyValuePair<char, string>(' ', a[ini + x])); x++; y++; }
                    else if (x < n && (y >= m || dp[x + 1, y] >= dp[x, y + 1])) { ops.Add(new KeyValuePair<char, string>('-', a[ini + x])); x++; }
                    else { ops.Add(new KeyValuePair<char, string>('+', b[ini + y])); y++; }
                }
            }
            else
            {
                for (int i = ini; i < fa; i++) ops.Add(new KeyValuePair<char, string>('-', a[i]));
                for (int j = ini; j < fb; j++) ops.Add(new KeyValuePair<char, string>('+', b[j]));
            }
            for (int i = fa; i < a.Length; i++) ops.Add(new KeyValuePair<char, string>(' ', a[i]));

            // só os trechos alterados, com algumas linhas de contexto
            var mostrar = new bool[ops.Count];
            for (int i = 0; i < ops.Count; i++)
                if (ops[i].Key != ' ')
                    for (int k = Math.Max(0, i - contexto); k <= Math.Min(ops.Count - 1, i + contexto); k++) mostrar[k] = true;
            var saida = new List<string[]>();
            int ultimo = -1, total = 0;
            for (int i = 0; i < ops.Count; i++)
            {
                if (!mostrar[i]) continue;
                if (ultimo >= 0 && i > ultimo + 1) saida.Add(new[] { "@", "··· linha " + (i + 1) });
                else if (ultimo < 0 && i > 0) saida.Add(new[] { "@", "··· linha " + (i + 1) });
                if (saida.Count >= maximo) { total = ops.Skip(i).Count(o => o.Key != ' '); break; }
                saida.Add(new[] { ops[i].Key.ToString(), Cortar(ops[i].Value) });
                ultimo = i;
            }
            if (total > 0) saida.Add(new[] { "@", "(diff cortado: mais " + total + " linha(s) alteradas)" });
            return saida;
        }
    }

    /// Pedaços comparáveis de um cartridge: process, task, view, automação de cada task, XQuery e demais arquivos.
    public class Unidades
    {
        public Dictionary<string, string> Texto = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> Origem = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, HashSet<string>> ScriptsDaTarefa = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, Dictionary<string, string>> Atividades = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);

        static readonly string[] Textuais = { ".xml", ".xqy", ".xquery", ".xq", ".xsl", ".xslt", ".xsd", ".wsdl", ".properties", ".txt", ".json", ".sql", ".groovy", ".java", ".js" };
        static readonly string[] Compactados = { ".zip", ".jar", ".par" };
        static readonly HashSet<string> Nomeados = new HashSet<string> { "task", "view", "rule", "process", "status", "workgroup", "notification" };
        static readonly Regex Url = new Regex(@"<(?:[A-Za-z]+:)?url>\s*([^<]+?)\s*</", RegexOptions.Compiled);

        class Fonte { public string Caminho; public byte[] Dados; }

        static bool Termina(string nome, string[] lista) { string n = nome.ToLowerInvariant(); return lista.Any(n.EndsWith); }

        static IEnumerable<Fonte> Fontes(string caminho)
        {
            var saida = new List<Fonte>();
            if (Directory.Exists(caminho))
            {
                foreach (var f in Directory.EnumerateFiles(caminho, "*", SearchOption.AllDirectories))
                {
                    string rel = f.Substring(caminho.Length).TrimStart('\\', '/').Replace('\\', '/');
                    if (rel.StartsWith(".git/") || rel.Contains("/.git/") || rel.Contains("/.svn/") || rel.StartsWith(".svn/")) continue;
                    if (!Termina(f, Textuais) || new FileInfo(f).Length > 8 * 1024 * 1024) continue;
                    saida.Add(new Fonte { Caminho = rel, Dados = File.ReadAllBytes(f) });
                }
            }
            else if (File.Exists(caminho))
            {
                if (Termina(caminho, Compactados))
                    using (var zip = ZipFile.OpenRead(caminho)) LerZip(zip, "", 0, saida);
                else if (Termina(caminho, Textuais))
                    saida.Add(new Fonte { Caminho = Path.GetFileName(caminho), Dados = File.ReadAllBytes(caminho) });
            }
            return saida;
        }

        static void LerZip(ZipArchive zip, string prefixo, int nivel, List<Fonte> saida)
        {
            foreach (var e in zip.Entries)
            {
                if (string.IsNullOrEmpty(e.Name) || e.Length > 8 * 1024 * 1024) continue;
                string cam = prefixo + e.FullName;
                if (Termina(e.Name, Compactados))
                {
                    if (nivel >= 2) continue;
                    try
                    {
                        byte[] d; using (var s = e.Open()) d = Leitor.LerTudo(s);
                        using (var interno = new ZipArchive(new MemoryStream(d), ZipArchiveMode.Read)) LerZip(interno, cam + "/", nivel + 1, saida);
                    }
                    catch (Exception) { }
                    continue;
                }
                if (!Termina(e.Name, Textuais) && !e.FullName.StartsWith("META-INF/")) continue;
                byte[] b; using (var s = e.Open()) b = Leitor.LerTudo(s);
                saida.Add(new Fonte { Caminho = cam, Dados = b });
            }
        }

        static string Decodificar(byte[] d)
        {
            string t = new UTF8Encoding(false).GetString(d);
            if (t.Length > 0 && t[0] == '﻿') t = t.Substring(1);
            return t.Replace("\r\n", "\n").Replace('\r', '\n');
        }

        /// XML formatado de forma estável (ignora mudanças só de espaço/quebra de linha).
        public static string Bonito(XElement e)
        {
            var c = new XElement(e);
            foreach (var t in c.DescendantNodes().OfType<XText>().ToList())
                if (string.IsNullOrWhiteSpace(t.Value)) t.Remove(); else t.Value = t.Value.Trim();
            return c.ToString(SaveOptions.None).Replace("\r\n", "\n");
        }

        static string Nome(XElement e) { var a = e.Attribute("name"); return a != null ? a.Value : null; }

        // a versão do cartridge aparece em vários XML (ex.: <cartridgeVersion> de cada automação) e muda a cada build:
        // troca por um marcador para não acusar tudo como alterado
        List<string> versoes = new List<string>();
        const string MarcaVersao = "{versão do cartridge}";

        void Por(string chave, string texto, string origem)
        {
            foreach (var v in versoes) texto = texto.Replace(v, MarcaVersao);
            string atual;
            if (Texto.TryGetValue(chave, out atual)) { if (!atual.Contains(texto)) Texto[chave] = atual + "\n" + texto; }
            else { Texto[chave] = texto; Origem[chave] = origem; }
        }

        public static Unidades Ler(IEnumerable<string> caminhos)
        {
            var u = new Unidades();
            var lista = caminhos.ToList();
            foreach (var c in lista)
            {
                try
                {
                    var info = InfoCartridge.Ler(c);
                    if (info != null && !string.IsNullOrEmpty(info.Versao) && info.Versao.Count(ch => ch == '.') >= 2)
                    {
                        string v = info.Versao.TrimStart('v', 'V');
                        u.versoes.Add(v);
                        // 1.2.74.0.0 também aparece como 1.2.74
                        string curta = string.Join(".", v.Split('.').Take(3));
                        if (curta != v) u.versoes.Add(curta);
                    }
                }
                catch (Exception) { }
            }
            u.versoes = u.versoes.Distinct().OrderByDescending(x => x.Length).ToList();
            var fontes = lista.SelectMany(Fontes).ToList();
            // o automationMap principal (o resources.zip costuma trazer uma cópia dele)
            string mapaPrincipal = fontes.Where(f => f.Caminho.EndsWith("automationMap.xml", StringComparison.OrdinalIgnoreCase))
                                         .Select(f => f.Caminho).OrderBy(c => c.Count(ch => ch == '/')).FirstOrDefault();
            bool temMapa = mapaPrincipal != null;
            var automacoes = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            var urls = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            var scripts = new List<string>();

            foreach (var f in fontes)
            {
                string cam = f.Caminho, ext = Path.GetExtension(cam).ToLowerInvariant();
                if (cam.StartsWith("META-INF/", StringComparison.OrdinalIgnoreCase)) continue;   // muda a cada build
                if (ext != ".xml")
                {
                    string chave = (ext == ".xqy" || ext == ".xquery" || ext == ".xq" || ext == ".xsl" || ext == ".xslt" || cam.Contains("resources")) ? "script:" + cam : "arquivo:" + cam;
                    if (chave.StartsWith("script:")) scripts.Add(cam);
                    u.Por(chave, Decodificar(f.Dados), cam);
                    continue;
                }
                var raiz = Leitor.Parse(f.Dados);
                if (raiz == null) { u.Por("arquivo:" + cam, Decodificar(f.Dados), cam); continue; }
                string tag = X.Tag(raiz);
                var automators = raiz.DescendantsAndSelf().Where(e => X.Tag(e) == "taskautomator").ToList();
                if (automators.Count > 0)
                {
                    if (temMapa && cam != mapaPrincipal) continue;   // os arquivos soltos e as cópias repetem o automationMap principal
                    foreach (var ta in automators)
                    {
                        string tarefa = TarefaDoAutomator(ta);
                        if (tarefa == null) continue;
                        string txt = Bonito(ta);
                        List<string> l;
                        if (!automacoes.TryGetValue(tarefa, out l)) automacoes[tarefa] = l = new List<string>();
                        if (!l.Contains(txt)) l.Add(txt);
                        HashSet<string> us;
                        if (!urls.TryGetValue(tarefa, out us)) urls[tarefa] = us = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        foreach (Match mt in Url.Matches(txt)) us.Add(mt.Groups[1].Value);
                    }
                    continue;
                }
                if (tag == "process" && Nome(raiz) != null)
                {
                    string p = Nome(raiz);
                    u.Por("process:" + p, Bonito(raiz), cam);
                    var ativ = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var a in raiz.Elements().Where(e => X.Tag(e) == "activity" && Nome(e) != null)) ativ[Nome(a)] = Bonito(a);
                    u.Atividades[p] = ativ;
                    continue;
                }
                if (Nomeados.Contains(tag) && Nome(raiz) != null) { u.Por(tag + ":" + Nome(raiz), Bonito(raiz), cam); continue; }
                // arquivo grande do modelo: separa cada task/rule/... nomeado; o resto vira um bloco só
                var copia = new XElement(raiz);
                var filhos = copia.Elements().Where(e => Nomeados.Contains(X.Tag(e)) && Nome(e) != null).ToList();
                foreach (var e in filhos) { u.Por(X.Tag(e) + ":" + Nome(e), Bonito(e), cam); e.Remove(); }
                u.Por("arquivo:" + cam, Bonito(copia), cam);
            }
            foreach (var kv in automacoes) { kv.Value.Sort(StringComparer.Ordinal); u.Por("auto:" + kv.Key, string.Join("\n", kv.Value), "automationMap"); }
            // XQuery de cada task: o arquivo cujo nome bate com a url do am:script
            foreach (var kv in urls)
            {
                var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var url in kv.Value)
                {
                    string arq = url.Split('/').Last();
                    if (arq.Length == 0) continue;
                    var cands = scripts.Where(s => s.EndsWith("/" + arq, StringComparison.OrdinalIgnoreCase) || s.Equals(arq, StringComparison.OrdinalIgnoreCase)).ToList();
                    if (cands.Count > 1)
                    {
                        var partes = url.Split('/');
                        string dir = partes.Length > 1 ? partes[partes.Length - 2] : "";
                        var melhor = cands.Where(s => s.EndsWith("/" + dir + "/" + arq, StringComparison.OrdinalIgnoreCase)).ToList();
                        if (melhor.Count > 0) cands = melhor;
                    }
                    foreach (var c in cands) set.Add("script:" + c);
                }
                u.ScriptsDaTarefa[kv.Key] = set;
            }
            return u;
        }

        static string TarefaDoAutomator(XElement ta)
        {
            var rec = ta.Elements().FirstOrDefault(e => X.Tag(e) == "receive");
            string t = rec != null ? X.FilhoTexto(rec, new[] { "mnemonic" }) : null;
            if (t == null)
            {
                string plugin = X.FilhoTexto(ta, new[] { "pluginJndiName", "ejbName" });
                if (plugin != null) t = plugin.Split('.')[0];
            }
            return t;
        }
    }

    public static class Comparacao
    {
        const int Contexto = 3, MaxLinhas = 400;

        static string Rotulo(string chave)
        {
            int i = chave.IndexOf(':');
            string tipo = chave.Substring(0, i), nome = chave.Substring(i + 1);
            switch (tipo)
            {
                case "process": return "process " + nome;
                case "task": return "definição da task " + nome;
                case "view": return "view da task " + nome;
                case "auto": return "automação da task " + nome + " (automationMap)";
                case "script": return "XQuery " + nome.Split('/').Last() + "  (" + nome + ")";
                case "rule": return "rule " + nome;
                default: return nome;
            }
        }

        static string Estado(Unidades a, Unidades b, string chave)
        {
            string ta, tb;
            bool ea = a.Texto.TryGetValue(chave, out ta), eb = b.Texto.TryGetValue(chave, out tb);
            if (!ea && !eb) return null;
            if (!ea) return "novo";
            if (!eb) return "removido";
            return ta == tb ? null : "alterado";
        }

        static Dictionary<string, object> Diff(Unidades antes, Unidades depois, string chave, string no)
        {
            string ta, tb;
            antes.Texto.TryGetValue(chave, out ta); depois.Texto.TryGetValue(chave, out tb);
            string est = ta == null ? "novo" : tb == null ? "removido" : "alterado";
            return new Dictionary<string, object> { { "t", Rotulo(chave) }, { "e", est }, { "no", no }, { "l", Diferenca.Linhas(ta ?? "", tb ?? "", Contexto, MaxLinhas) } };
        }

        static HashSet<string> UnidadesDaTarefa(string t, Unidades a, Unidades b)
        {
            var s = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "task:" + t, "view:" + t, "auto:" + t };
            HashSet<string> sc;
            if (a.ScriptsDaTarefa.TryGetValue(t, out sc)) s.UnionWith(sc);
            if (b.ScriptsDaTarefa.TryGetValue(t, out sc)) s.UnionWith(sc);
            return s;
        }

        static string Aresta(ArestaProc e) { return e.Origem + " → " + e.Destino + (string.IsNullOrEmpty(e.Rotulo) ? "" : "  [" + e.Rotulo + "]"); }

        static List<string> FilasDe(Modelo m, string t)
        {
            List<Fila> l;
            return t != null && m.Filas.TryGetValue(t, out l) ? l.Select(f => (f.Sentido == "envia" ? "envia para " : f.Sentido == "resposta" ? "resposta em " : "recebe de ") + f.Nome).ToList() : new List<string>();
        }

        /// Monta os dados da comparação para a página HTML.
        public static Dictionary<string, object> Comparar(Carga atual, Carga anterior, Action<string> log)
        {
            log("Comparando com a versão anterior...");
            var ua = Unidades.Ler(anterior.Caminhos);
            var un = Unidades.Ler(atual.Caminhos);
            Modelo ma = anterior.Modelo, mn = atual.Modelo;
            var usadas = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var processos = new Dictionary<string, object>();
            int alterados = 0, novos = 0, removidos = 0;

            var nomes = mn.Processos.Keys.Concat(ma.Processos.Keys.Where(k => !mn.Processos.Contains(k))).ToList();
            foreach (var nome in nomes)
            {
                Processo pa = ma.Processos.Get(nome), pn = mn.Processos.Get(nome);
                var mud = new List<string[]>();
                var diffs = new List<Dictionary<string, object>>();
                var estNos = new Dictionary<string, string>();
                var rem = new List<string>();
                usadas.Add("process:" + nome);
                foreach (var p in new[] { pa, pn }) if (p != null) foreach (var n in p.Nos.Values) if (n.Ref != null) usadas.UnionWith(UnidadesDaTarefa(n.Ref, ua, un));
                string estado;
                if (pa == null) { estado = "novo"; novos++; mud.Add(new[] { "novo", "Process novo nesta versão (" + pn.Nos.Count + " elemento(s)).", null }); }
                else if (pn == null) { estado = "removido"; removidos++; mud.Add(new[] { "removido", "Process removido nesta versão.", null }); }
                else
                {
                    if ((pa.Descricao ?? "") != (pn.Descricao ?? "")) mud.Add(new[] { "alterado", "Descrição: \"" + pa.Descricao + "\" → \"" + pn.Descricao + "\"", null });
                    if ((pa.Inicio ?? "") != (pn.Inicio ?? "")) mud.Add(new[] { "alterado", "Começa por " + pn.Inicio + " (antes: " + pa.Inicio + ")", pn.Inicio });
                    foreach (var k in pn.Nos.Keys.Where(k => !pa.Nos.Contains(k)))
                    { estNos[k] = "novo"; mud.Add(new[] { "novo", "Nova: " + pn.Nos[k].Rotulo + (pn.Nos[k].Ref != null && pn.Nos[k].Ref != k ? "  (task " + pn.Nos[k].Ref + ")" : ""), k }); }
                    foreach (var k in pa.Nos.Keys.Where(k => !pn.Nos.Contains(k)))
                    { rem.Add(pa.Nos[k].Rotulo); mud.Add(new[] { "removido", "Removida: " + pa.Nos[k].Rotulo, null }); }
                    var ea = new HashSet<string>(pa.Arestas.Select(Aresta)); var en = new HashSet<string>(pn.Arestas.Select(Aresta));
                    foreach (var e in pn.Arestas.Where(x => !ea.Contains(Aresta(x)))) mud.Add(new[] { "novo", "Nova ligação: " + Aresta(e), e.Origem });
                    foreach (var e in pa.Arestas.Where(x => !en.Contains(Aresta(x)))) mud.Add(new[] { "removido", "Ligação removida: " + Aresta(e), pn.Nos.Contains(e.Origem) ? e.Origem : null });

                    Dictionary<string, string> aa, an;
                    ua.Atividades.TryGetValue(nome, out aa); un.Atividades.TryGetValue(nome, out an);
                    foreach (var k in pn.Nos.Keys.Where(pa.Nos.Contains))
                    {
                        NoProc na = pa.Nos[k], nn = pn.Nos[k];
                        bool mexeu = false;
                        if ((na.Ref ?? "") != (nn.Ref ?? "")) { mud.Add(new[] { "alterado", k + ": passa a usar a task " + nn.Ref + " (antes " + na.Ref + ")", k }); mexeu = true; }
                        string xa = null, xn = null;
                        if (aa != null) aa.TryGetValue(k, out xa);
                        if (an != null) an.TryGetValue(k, out xn);
                        if (xa != null && xn != null && xa != xn) { mud.Add(new[] { "alterado", k + ": atividade alterada no process (veja o diff do process)", k }); mexeu = true; }
                        var fa = FilasDe(ma, na.Ref ?? k); var fn = FilasDe(mn, nn.Ref ?? k);
                        foreach (var f in fn.Where(f => !fa.Contains(f))) { mud.Add(new[] { "novo", k + ": fila — " + f, k }); mexeu = true; }
                        foreach (var f in fa.Where(f => !fn.Contains(f))) { mud.Add(new[] { "removido", k + ": fila — " + f, k }); mexeu = true; }
                        if (nn.Ref != null)
                            foreach (var ch in UnidadesDaTarefa(nn.Ref, ua, un).OrderBy(x => x))
                            {
                                string est = Estado(ua, un, ch);
                                if (est == null) continue;
                                mud.Add(new[] { est == "novo" ? "novo" : est == "removido" ? "removido" : "alterado", k + ": " + Rotulo(ch) + (est == "alterado" ? " alterada" : est == "novo" ? " (nova)" : " (removida)"), k });
                                diffs.Add(Diff(ua, un, ch, k));
                                mexeu = true;
                            }
                        if (mexeu) estNos[k] = "alterado";
                    }
                    if (Estado(ua, un, "process:" + nome) != null) diffs.Insert(0, Diff(ua, un, "process:" + nome, null));
                    if (mud.Count == 0 && diffs.Count > 0) mud.Add(new[] { "alterado", "XML do process alterado (veja o diff).", null });
                    if (mud.Count == 0) continue;
                    estado = "alterado"; alterados++;
                }
                var p0 = pn ?? pa;
                processos[nome] = new Dictionary<string, object> {
                    { "e", estado }, { "desc", p0.Descricao ?? "" }, { "m", mud }, { "nos", estNos }, { "rem", rem }, { "diffs", diffs } };
            }

            // orquestração: patterns, functions e dependências por fulfillment mode
            var orq = new List<Dictionary<string, object>>();
            var pads = mn.Padroes.Keys.Concat(ma.Padroes.Keys.Where(k => !mn.Padroes.Contains(k))).ToList();
            foreach (var pnome in pads)
            {
                Padrao a = ma.Padroes.Get(pnome), n = mn.Padroes.Get(pnome);
                if (a == null || n == null)
                {
                    orq.Add(new Dictionary<string, object> { { "p", pnome }, { "modo", "" }, { "m", new List<string[]> { new[] { a == null ? "novo" : "removido", a == null ? "Fulfillment pattern novo" : "Fulfillment pattern removido" } } } });
                    continue;
                }
                foreach (var modo in n.Modos.Keys.Union(a.Modos.Keys))
                {
                    BlocoModo ba = a.Modos.Get(modo), bn = n.Modos.Get(modo);
                    var m = new List<string[]>();
                    if (ba == null) m.Add(new[] { "novo", "Passa a ter o fulfillment mode " + modo });
                    else if (bn == null) m.Add(new[] { "removido", "Deixa de ter o fulfillment mode " + modo });
                    else
                    {
                        foreach (var c in bn.Componentes.Where(c => !ba.Componentes.Contains(c))) m.Add(new[] { "novo", "Nova function: " + c });
                        foreach (var c in ba.Componentes.Where(c => !bn.Componentes.Contains(c))) m.Add(new[] { "removido", "Function removida: " + c });
                        Func<Dep, string> dt = d => (d.Produto != null ? d.Produto + " › " : "") + d.Origem + " → " + d.Destino + (string.IsNullOrEmpty(d.Tipo) ? "" : " [" + d.Tipo + "]");
                        var da = new HashSet<string>(ba.Deps.Select(dt)); var dn = new HashSet<string>(bn.Deps.Select(dt));
                        foreach (var d in dn.Where(x => !da.Contains(x))) m.Add(new[] { "novo", "Nova dependência: " + d });
                        foreach (var d in da.Where(x => !dn.Contains(x))) m.Add(new[] { "removido", "Dependência removida: " + d });
                    }
                    if (m.Count > 0) orq.Add(new Dictionary<string, object> { { "p", pnome }, { "modo", modo }, { "m", m } });
                }
            }
            foreach (var cn in mn.Componentes.Keys.Where(ma.Componentes.Contains))
            {
                string pa = ma.Componentes[cn].Processo, pn = mn.Componentes[cn].Processo;
                if ((pa ?? "") != (pn ?? ""))
                    orq.Add(new Dictionary<string, object> { { "p", "Function " + cn }, { "modo", "" }, { "m", new List<string[]> { new[] { "alterado", "Agora executa o process " + pn + " (antes " + pa + ")" } } } });
            }

            // arquivos alterados que não pertencem a nenhum process listado
            var outros = new List<Dictionary<string, object>>();
            int qtdOutros = 0;
            foreach (var ch in un.Texto.Keys.Union(ua.Texto.Keys, StringComparer.OrdinalIgnoreCase).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
            {
                if (usadas.Contains(ch) || ch.StartsWith("process:")) continue;
                if (Estado(ua, un, ch) == null) continue;
                qtdOutros++;
                if (outros.Count < 300) outros.Add(Diff(ua, un, ch, null));
            }

            log("  " + alterados + " process(es) alterado(s), " + novos + " novo(s), " + removidos + " removido(s); " +
                orq.Count + " mudança(s) na orquestração; " + qtdOutros + " outro(s) arquivo(s) alterado(s).");
            return new Dictionary<string, object> {
                { "de", anterior.ResumoVersoes }, { "para", atual.ResumoVersoes },
                { "resumo", new Dictionary<string, object> { { "alterados", alterados }, { "novos", novos }, { "removidos", removidos }, { "orq", orq.Count }, { "outros", qtdOutros } } },
                { "processos", processos }, { "orq", orq }, { "arquivos", outros } };
        }
    }
}
