// Histórico de alterações dos processes a partir do repositório (Git ou SVN) do projeto do Design Studio.
// Usa os comandos git/svn instalados na máquina; nada é enviado para fora.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;

namespace OsmFluxos
{
    public static class Historico
    {
        const int Commits = 5, ComDiff = 3, MaxArquivos = 40, MaxLinhasDiff = 500;

        static string Tipo(string pasta, out string raiz)
        {
            raiz = null;
            for (var d = new DirectoryInfo(pasta); d != null; d = d.Parent)
            {
                if (Directory.Exists(Path.Combine(d.FullName, ".git")) || File.Exists(Path.Combine(d.FullName, ".git"))) { raiz = d.FullName; return "git"; }
                if (Directory.Exists(Path.Combine(d.FullName, ".svn"))) { raiz = d.FullName; return "svn"; }
            }
            return null;
        }

        /// Roda um comando e devolve a saída (null se falhar).
        static string Rodar(string exe, string args, string pasta, out string erro)
        {
            erro = null;
            try
            {
                var psi = new ProcessStartInfo(exe, args)
                {
                    WorkingDirectory = pasta, UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardOutput = true, RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
                };
                psi.EnvironmentVariables["LC_ALL"] = "C.UTF-8";
                psi.EnvironmentVariables["GIT_PAGER"] = "cat";
                using (var p = Process.Start(psi))
                {
                    var saida = p.StandardOutput.ReadToEndAsync();
                    var err = p.StandardError.ReadToEndAsync();
                    if (!p.WaitForExit(60000)) { try { p.Kill(); } catch (Exception) { } erro = "tempo esgotado"; return null; }
                    erro = err.Result;
                    return p.ExitCode == 0 ? saida.Result : null;
                }
            }
            catch (Exception ex) { erro = ex.Message; return null; }
        }

        static string Aspas(string s) { return "\"" + s.Replace("\"", "\\\"") + "\""; }

        static List<string[]> LinhasDiff(string texto)
        {
            var l = new List<string[]>();
            if (texto == null) return l;
            foreach (var bruta in texto.Replace("\r\n", "\n").Split('\n'))
            {
                if (l.Count >= MaxLinhasDiff) { l.Add(new[] { "@", "(diff cortado)" }); break; }
                string s = bruta.Length > 400 ? bruta.Substring(0, 400) + " …" : bruta;
                if (s.StartsWith("diff --git") || s.StartsWith("Index: ")) l.Add(new[] { "f", s.StartsWith("Index: ") ? s.Substring(7) : s.Split(new[] { " b/" }, StringSplitOptions.None).Last() });
                else if (s.StartsWith("+++") || s.StartsWith("---") || s.StartsWith("index ") || s.StartsWith("=====") || s.StartsWith("new file mode") || s.StartsWith("deleted file mode")) continue;
                else if (s.StartsWith("@@")) l.Add(new[] { "@", s });
                else if (s.StartsWith("+")) l.Add(new[] { "+", s.Substring(1) });
                else if (s.StartsWith("-")) l.Add(new[] { "-", s.Substring(1) });
                else if (s.StartsWith(" ")) l.Add(new[] { " ", s.Substring(1) });
            }
            return l;
        }

        /// processos: nome do process -> nomes que identificam os arquivos dele (process, tasks, XQuery).
        public static Dictionary<string, object> Ler(string pasta, Dictionary<string, HashSet<string>> processos, Action<string> log)
        {
            if (string.IsNullOrWhiteSpace(pasta) || !Directory.Exists(pasta)) return null;
            string raiz;
            string tipo = Tipo(pasta, out raiz);
            if (tipo == null) { log("  Histórico: a pasta " + pasta + " não está num repositório Git nem SVN."); return null; }
            string erro;
            if (Rodar(tipo, "--version", raiz, out erro) == null) { log("  Histórico: o comando \"" + tipo + "\" não foi encontrado. Instale o " + (tipo == "git" ? "Git" : "cliente SVN de linha de comando") + " ou coloque-o no PATH."); return null; }
            log("Lendo o histórico do " + (tipo == "git" ? "Git" : "SVN") + " em " + raiz + "...");

            // índice dos arquivos da pasta: nome (com e sem extensão) -> caminhos relativos à raiz do repositório
            var indice = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in Directory.EnumerateFiles(pasta, "*", SearchOption.AllDirectories))
            {
                string rel = f.Substring(raiz.Length).TrimStart('\\', '/').Replace('\\', '/');
                if (rel.StartsWith(".git/") || rel.Contains("/.git/") || rel.StartsWith(".svn/") || rel.Contains("/.svn/") || rel.Contains("/bin/") || rel.Contains("/out/") || rel.Contains("/target/")) continue;
                foreach (var chave in new[] { Path.GetFileName(f), Path.GetFileNameWithoutExtension(f) })
                {
                    List<string> l;
                    if (!indice.TryGetValue(chave, out l)) indice[chave] = l = new List<string>();
                    if (!l.Contains(rel)) l.Add(rel);
                }
            }

            var saida = new Dictionary<string, object>();
            int feitos = 0;
            foreach (var kv in processos)
            {
                var arquivos = new List<string>();
                List<string> l;
                if (indice.TryGetValue(kv.Key, out l)) arquivos.AddRange(l);
                foreach (var n in kv.Value) if (indice.TryGetValue(n, out l)) arquivos.AddRange(l.Where(x => !arquivos.Contains(x)));
                if (arquivos.Count == 0) continue;
                arquivos = arquivos.Take(MaxArquivos).ToList();
                string alvos = string.Join(" ", arquivos.Select(Aspas));
                var commits = tipo == "git" ? LogGit(raiz, alvos) : LogSvn(raiz, alvos);
                if (commits == null || commits.Count == 0) continue;
                saida[kv.Key] = new Dictionary<string, object> { { "arquivos", arquivos }, { "c", commits } };
                if (++feitos % 25 == 0) log("  ... " + feitos + " process(es) com histórico");
            }
            log("  Histórico encontrado para " + saida.Count + " de " + processos.Count + " process(es).");
            return new Dictionary<string, object> { { "tipo", tipo }, { "repo", raiz }, { "processos", saida } };
        }

        static List<Dictionary<string, object>> LogGit(string raiz, string alvos)
        {
            string erro;
            string log = Rodar("git", "-c core.quotepath=off log -n " + Commits + " --date=format:\"%d/%m/%Y %H:%M\" --pretty=format:\"%H%x1f%ad%x1f%an%x1f%s%x1e\" -- " + alvos, raiz, out erro);
            if (log == null) return null;
            var lista = new List<Dictionary<string, object>>();
            foreach (var reg in log.Split('\x1e'))
            {
                var p = reg.Trim('\n', '\r', ' ').Split('\x1f');
                if (p.Length < 4) continue;
                var c = new Dictionary<string, object> { { "id", p[0].Substring(0, Math.Min(10, p[0].Length)) }, { "data", p[1] }, { "autor", p[2] }, { "msg", p[3] } };
                if (lista.Count < ComDiff)
                    c["l"] = LinhasDiff(Rodar("git", "-c core.quotepath=off show --no-color --format= -U3 " + p[0] + " -- " + alvos, raiz, out erro));
                lista.Add(c);
            }
            return lista;
        }

        static List<Dictionary<string, object>> LogSvn(string raiz, string alvos)
        {
            string erro;
            string xml = Rodar("svn", "log --xml -l " + Commits + " " + alvos, raiz, out erro);
            if (xml == null) return null;
            var lista = new List<Dictionary<string, object>>();
            try
            {
                foreach (var e in XElement.Parse(xml).Elements("logentry"))
                {
                    string rev = (string)e.Attribute("revision"), data = (string)e.Element("date");
                    DateTime dt;
                    if (data != null && DateTime.TryParse(data, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out dt))
                        data = dt.ToLocalTime().ToString("dd/MM/yyyy HH:mm");
                    var c = new Dictionary<string, object> { { "id", "r" + rev }, { "data", data ?? "" }, { "autor", (string)e.Element("author") ?? "" }, { "msg", ((string)e.Element("msg") ?? "").Trim() } };
                    if (lista.Count < ComDiff) c["l"] = LinhasDiff(Rodar("svn", "diff -c " + rev + " " + alvos, raiz, out erro));
                    lista.Add(c);
                }
            }
            catch (Exception) { return null; }
            return lista;
        }
    }
}
