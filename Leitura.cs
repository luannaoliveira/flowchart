// Leitura dos cartridges: .par (zip), zips/jars aninhados, pastas e XML soltos.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace OsmFluxos
{
    public class ArquivoXml
    {
        public string Cartridge;
        public string Caminho;
        public XElement Raiz;
        public string Origem { get { return Cartridge + ": " + Caminho; } }
    }

    /// Versão do cartridge, lida do META-INF/MANIFEST.MF (ou META-INF/manifest.xml) do .par.
    public class InfoCartridge
    {
        public string Arquivo, Nome, Versao, Build, Data, Osm;

        public string Resumo
        {
            get
            {
                if (Versao == null) return (Nome ?? Arquivo) + " (versão não encontrada)";
                var p = new List<string> { (Nome ?? Arquivo) + " v" + Versao };
                if (Build != null) p.Add("build " + Build);
                if (Data != null) p.Add(Data);
                if (Osm != null) p.Add("OSM " + Osm);
                return string.Join(" · ", p);
            }
        }

        static string Formatar(string data)
        {
            DateTime d;
            return DateTime.TryParseExact(data, "yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture,
                                          System.Globalization.DateTimeStyles.None, out d) ? d.ToString("dd/MM/yyyy HH:mm") : data;
        }

        static void LerManifestMf(string texto, InfoCartridge i)
        {
            var campos = new Dictionary<string, string>();
            string chave = null;
            foreach (var bruta in texto.Replace("\r", "").Split('\n'))
            {
                if (bruta.StartsWith(" ") && chave != null) { campos[chave] += bruta.Substring(1); continue; }
                int k = bruta.IndexOf(':');
                if (k <= 0) continue;
                chave = bruta.Substring(0, k).Trim();
                campos[chave] = bruta.Substring(k + 1).Trim();
            }
            string v;
            if (campos.TryGetValue("Bundle-SymbolicName", out v)) i.Nome = v.Split(';')[0].Trim();
            if (campos.TryGetValue("Bundle-Version", out v)) i.Versao = v;
            if (campos.TryGetValue("Bundle-BuildNumber", out v)) i.Build = v;
            if (campos.TryGetValue("Bundle-BuildTime", out v)) i.Data = Formatar(v);
            if (campos.TryGetValue("Bundle-RequiredTargetVersion", out v)) i.Osm = v;
        }

        static void LerManifestXml(string texto, InfoCartridge i)
        {
            try
            {
                var x = XElement.Parse(texto);
                foreach (var e in x.Descendants())
                {
                    string t = e.Name.LocalName;
                    if (t == "Name" && i.Nome == null) i.Nome = e.Value.Trim();
                    if (t == "Version" && i.Versao == null) i.Versao = e.Value.Trim();
                    if (t == "BuildID" && i.Build == null) i.Build = e.Value.Trim();
                }
            }
            catch (Exception) { }
        }

        public static InfoCartridge Ler(string caminho)
        {
            var i = new InfoCartridge { Arquivo = Path.GetFileName(caminho.TrimEnd('\\', '/')) };
            try
            {
                if (Directory.Exists(caminho))
                {
                    string mf = Path.Combine(caminho, "META-INF", "MANIFEST.MF"), mx = Path.Combine(caminho, "META-INF", "manifest.xml");
                    if (File.Exists(mf)) LerManifestMf(File.ReadAllText(mf), i);
                    if (File.Exists(mx)) LerManifestXml(File.ReadAllText(mx), i);
                    return i;
                }
                using (var zip = ZipFile.OpenRead(caminho))
                {
                    var mf = zip.Entries.FirstOrDefault(e => e.FullName.Equals("META-INF/MANIFEST.MF", StringComparison.OrdinalIgnoreCase));
                    if (mf != null) using (var r = new StreamReader(mf.Open(), Encoding.UTF8)) LerManifestMf(r.ReadToEnd(), i);
                    var mx = zip.Entries.FirstOrDefault(e => e.FullName.Equals("META-INF/manifest.xml", StringComparison.OrdinalIgnoreCase));
                    if (mx != null) using (var r = new StreamReader(mx.Open(), Encoding.UTF8)) LerManifestXml(r.ReadToEnd(), i);
                }
            }
            catch (Exception) { }
            return i;
        }
    }

    public static class Leitor
    {
        static readonly string[] Compactados = { ".par", ".zip", ".jar", ".ear", ".war", ".cpar" };
        static readonly string[] Binarios = { ".class", ".png", ".gif", ".jpg", ".jpeg", ".ico", ".bmp", ".so", ".dll", ".exe",
                                              ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ser", ".bin", ".mf", ".properties" };
        const long TamanhoMaximo = 60L * 1024 * 1024;
        const int ProfundidadeMaxima = 4;

        static bool Termina(string nome, string[] lista)
        {
            string b = nome.ToLowerInvariant();
            return lista.Any(e => b.EndsWith(e));
        }

        static bool PareceXml(byte[] dados)
        {
            int i = 0;
            if (dados.Length >= 3 && dados[0] == 0xEF && dados[1] == 0xBB && dados[2] == 0xBF) i = 3;
            while (i < dados.Length && i < 200 && (dados[i] == ' ' || dados[i] == '\t' || dados[i] == '\r' || dados[i] == '\n')) i++;
            return i < dados.Length && dados[i] == '<';
        }

        internal static XElement Parse(byte[] dados)
        {
            try
            {
                var cfg = new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null };
                using (var ms = new MemoryStream(dados))
                using (var r = XmlReader.Create(ms, cfg))
                    return XElement.Load(r);
            }
            catch (Exception) { }
            try
            {
                // alguns arquivos (ex.: automation/*.xml) têm várias raízes: lê como fragmento dentro de uma raiz artificial
                var cfg = new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null, ConformanceLevel = ConformanceLevel.Fragment };
                var raiz = new XElement("fragmentos");
                using (var ms = new MemoryStream(dados))
                using (var r = XmlReader.Create(ms, cfg, ContextoFragmento()))
                {
                    r.MoveToContent();
                    while (!r.EOF)
                    {
                        if (r.NodeType == XmlNodeType.Element) raiz.Add(XNode.ReadFrom(r));
                        else r.Read();
                    }
                }
                return raiz.HasElements ? raiz : null;
            }
            catch (Exception) { return null; }
        }

        // prefixos usados nos arquivos de automação sem declarar o namespace
        static XmlParserContext ContextoFragmento()
        {
            var nt = new NameTable();
            var ns = new XmlNamespaceManager(nt);
            ns.AddNamespace("xsi", "http://www.w3.org/2001/XMLSchema-instance");
            ns.AddNamespace("am", "http://www.metasolv.com/OMS/AutomationMap/2001/11/23");
            ns.AddNamespace("db", "http://www.metasolv.com/Provisioning/database/DatabasePlugin/2006/02/28");
            return new XmlParserContext(nt, ns, null, XmlSpace.None);
        }

        internal static byte[] LerTudo(Stream s)
        {
            using (var ms = new MemoryStream()) { s.CopyTo(ms); return ms.ToArray(); }
        }

        static void LerZip(ZipArchive zip, string cartridge, string prefixo, int profundidade, List<ArquivoXml> saida, List<string> avisos)
        {
            foreach (var e in zip.Entries)
            {
                if (string.IsNullOrEmpty(e.Name)) continue;   // pasta
                string caminho = prefixo + e.FullName;
                if (e.Length > TamanhoMaximo) { avisos.Add(caminho + " (grande demais)"); continue; }
                if (Termina(e.Name, Compactados))
                {
                    if (profundidade >= ProfundidadeMaxima) continue;
                    try
                    {
                        byte[] dados;
                        using (var s = e.Open()) dados = LerTudo(s);
                        using (var interno = new ZipArchive(new MemoryStream(dados), ZipArchiveMode.Read))
                            LerZip(interno, cartridge, caminho + "!/", profundidade + 1, saida, avisos);
                    }
                    catch (Exception) { avisos.Add(caminho + " (compactado ilegível)"); }
                    continue;
                }
                if (Termina(e.Name, Binarios)) continue;
                byte[] b;
                using (var s = e.Open()) b = LerTudo(s);
                if (!PareceXml(b)) continue;
                var raiz = Parse(b);
                if (raiz == null) { avisos.Add(caminho + " (XML inválido)"); continue; }
                saida.Add(new ArquivoXml { Cartridge = cartridge, Caminho = caminho, Raiz = raiz });
            }
        }

        static void LerPasta(string pasta, List<ArquivoXml> saida, List<string> avisos)
        {
            string nome = Path.GetFileName(pasta.TrimEnd('\\', '/'));
            foreach (var arq in Directory.EnumerateFiles(pasta, "*", SearchOption.AllDirectories))
            {
                string rel = arq.Substring(pasta.Length).TrimStart('\\', '/').Replace('\\', '/');
                if (Termina(arq, Compactados)) { LerArquivo(arq, saida, avisos); continue; }
                if (Termina(arq, Binarios)) continue;
                try
                {
                    if (new FileInfo(arq).Length > TamanhoMaximo) continue;
                    var dados = File.ReadAllBytes(arq);
                    if (!PareceXml(dados)) continue;
                    var raiz = Parse(dados);
                    if (raiz == null) { avisos.Add(rel + " (XML inválido)"); continue; }
                    saida.Add(new ArquivoXml { Cartridge = nome, Caminho = rel, Raiz = raiz });
                }
                catch (IOException) { }
            }
        }

        public static void LerArquivo(string caminho, List<ArquivoXml> saida, List<string> avisos)
        {
            if (Directory.Exists(caminho)) { LerPasta(caminho, saida, avisos); return; }
            string nome = Path.GetFileName(caminho);
            try
            {
                using (var zip = ZipFile.OpenRead(caminho))
                    LerZip(zip, nome, "", 0, saida, avisos);
            }
            catch (InvalidDataException)
            {
                var dados = File.ReadAllBytes(caminho);
                var raiz = PareceXml(dados) ? Parse(dados) : null;
                if (raiz == null) throw new Exception("\"" + nome + "\" não é um .par/.zip válido nem um XML.");
                saida.Add(new ArquivoXml { Cartridge = nome, Caminho = nome, Raiz = raiz });
            }
        }

        public static List<ArquivoXml> LerVarios(IEnumerable<string> caminhos, List<string> avisos)
        {
            var saida = new List<ArquivoXml>();
            foreach (var c in caminhos) LerArquivo(c, saida, avisos);
            return saida;
        }
    }

    /// Utilidades de XML: nomes sem namespace e sem diferenciar maiúsculas.
    public static class X
    {
        static readonly XNamespace Xsi = "http://www.w3.org/2001/XMLSchema-instance";

        public static string Tag(XElement e) { return e.Name.LocalName.ToLowerInvariant(); }

        public static string XsiTipo(XElement e)
        {
            var a = e.Attribute(Xsi + "type");
            if (a == null) return "";
            string v = a.Value;
            int i = v.LastIndexOf(':');
            return (i >= 0 ? v.Substring(i + 1) : v).ToLowerInvariant();
        }

        public static bool EhXsiType(XAttribute a) { return a.Name == Xsi + "type"; }

        public static string Atributo(XElement e, IEnumerable<string> nomes)
        {
            if (nomes == null) return null;
            var alvo = new HashSet<string>(nomes.Select(n => n.ToLowerInvariant()));
            foreach (var a in e.Attributes())
            {
                if (a.IsNamespaceDeclaration) continue;
                if (alvo.Contains(a.Name.LocalName.ToLowerInvariant()) && !string.IsNullOrWhiteSpace(a.Value))
                    return a.Value.Trim();
            }
            return null;
        }

        public static string Texto(XElement e)
        {
            if (e.HasElements) return "";
            return (e.Value ?? "").Trim();
        }

        public static string FilhoTexto(XElement e, IEnumerable<string> nomes)
        {
            var alvo = new HashSet<string>(nomes.Select(n => n.ToLowerInvariant()));
            foreach (var f in e.Elements())
            {
                if (!alvo.Contains(Tag(f))) continue;
                string t = Texto(f);
                if (t.Length > 0) return t;
                string n = Atributo(f, new[] { "name", "ref", "id" });
                if (n != null) return n;
                foreach (var neto in f.Elements())
                {
                    string tn = Tag(neto);
                    if ((tn == "name" || tn == "ref" || tn == "entityname") && Texto(neto).Length > 0) return Texto(neto);
                }
            }
            return null;
        }

        public static string NomeDe(XElement e)
        {
            return Atributo(e, new[] { "name", "id", "label" }) ?? FilhoTexto(e, new[] { "name" });
        }

        public static bool TemFilhos(XElement e) { return e.HasElements; }

        public static bool Contem(string t, IEnumerable<string> lista) { return lista.Any(x => t.Contains(x)); }
    }
}
