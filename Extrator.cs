// Monta o modelo (fulfillment modes, patterns, functions, processes, tasks) a partir dos XML lidos.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace OsmFluxos
{
    public static class Extrator
    {
        public const string SemModo = "Sem fulfillment mode";

        // ------------------------------------------------------------ nomes

        public static string LimparNome(string v)
        {
            if (string.IsNullOrEmpty(v)) return v;
            v = v.Trim();
            v = Regex.Replace(v, @"^\{[^}]*\}", "");
            if (v.Contains(":") && !v.StartsWith("http")) v = v.Substring(v.LastIndexOf(':') + 1);
            if (v.Contains("/") && !v.StartsWith("http")) v = v.Substring(v.LastIndexOf('/') + 1);
            return v.Trim();
        }

        static Detalhes DetalhesDe(XElement el, string origem)
        {
            var d = new Detalhes();
            foreach (var a in el.Attributes())
            {
                if (a.IsNamespaceDeclaration) continue;
                if (X.EhXsiType(a)) d.Set("xsi:type", a.Value.Split(':').Last());
                else d.Set(a.Name.LocalName, a.Value);
            }
            foreach (var f in el.Elements())
            {
                if (f.HasElements) continue;
                string t = (f.Value ?? "").Trim();
                if (t.Length > 0 && t.Length <= 200) d.SetSeVazio(f.Name.LocalName, t);
            }
            d.Set("arquivo", origem);
            return d;
        }

        static string TipoPorPalavra(string texto, List<string[]> pares)
        {
            texto = texto.ToLowerInvariant();
            foreach (var p in pares) if (texto.Contains(p[0])) return p[1];
            return null;
        }

        // ------------------------------------------------------------ tarefas

        static void ExtrairTarefas(List<ArquivoXml> arquivos, Regras r, Modelo m)
        {
            var tags = new HashSet<string>(r.ListaBaixo("tarefa", "tags"));
            var pares = r.Pares("tarefa", "tipo_por_palavra");
            var auto = r.ListaBaixo("tarefa", "automacao_se_tiver_filho_contendo");
            foreach (var arq in arquivos)
                foreach (var el in arq.Raiz.DescendantsAndSelf())
                {
                    string t = X.Tag(el);
                    if (!tags.Contains(t) || !el.HasElements) continue;
                    string nome = X.NomeDe(el);
                    if (nome == null) continue;
                    nome = LimparNome(nome);
                    string tipo = TipoPorPalavra(t + " " + X.XsiTipo(el), pares);
                    if (tipo == null && el.Descendants().Any(d => X.Contem(X.Tag(d), auto))) tipo = "automacao";
                    string sub = null;
                    foreach (var sp in el.Descendants().Where(d => X.Tag(d) == "subprocess"))
                    {
                        var pr = sp.Elements().FirstOrDefault(d => X.Tag(d) == "process");
                        if (pr != null) { sub = LimparNome(X.NomeDe(pr) ?? X.Texto(pr)); break; }
                    }
                    if (sub == null && X.XsiTipo(el).Contains("subprocess")) tipo = tipo ?? "subprocesso";
                    Tarefa atual;
                    if (m.Tarefas.TryGetValue(nome, out atual) && atual.Tipo != null && tipo == null && sub == null) continue;
                    m.Tarefas[nome] = new Tarefa { Tipo = tipo, Origem = arq.Origem, Subprocesso = sub, Detalhes = DetalhesDe(el, arq.Origem) };
                }
        }

        // ------------------------------------------------------------ filas das automações

        /// Lê os taskAutomator (automation/automationMap.xml e afins) e guarda, por task, as filas JMS:
        /// implement/to (envia), implement/replyTo (resposta) e receive/jmsSource/from (recebe).
        /// Os nomes %{variavel} são resolvidos pelas propriedades do META-INF/cartridge.xml quando existirem.
        static void ExtrairFilas(List<ArquivoXml> arquivos, Modelo m)
        {
            var props = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var arq in arquivos)
                foreach (var el in arq.Raiz.DescendantsAndSelf().Where(e => X.Tag(e) == "property"))
                {
                    string nome = X.Atributo(el, new[] { "name" });
                    string valor = X.FilhoTexto(el, new[] { "defaultValue", "value" });
                    if (nome != null && valor != null && !props.ContainsKey(nome)) props[nome] = valor;
                }

            Func<XElement, string> jndi = dest =>
            {
                if (dest == null) return null;
                var j = dest.Descendants().FirstOrDefault(d => X.Tag(d) == "jndiname" || X.Tag(d) == "destination" || X.Tag(d) == "queue");
                string t = j != null ? X.Texto(j) : X.Texto(dest);
                return t.Length > 0 ? t : null;
            };

            foreach (var arq in arquivos)
                foreach (var ta in arq.Raiz.DescendantsAndSelf().Where(e => X.Tag(e) == "taskautomator"))
                {
                    var rec = ta.Elements().FirstOrDefault(e => X.Tag(e) == "receive");
                    var imp = ta.Elements().FirstOrDefault(e => X.Tag(e) == "implement");
                    string tarefa = null;
                    if (rec != null) tarefa = X.FilhoTexto(rec, new[] { "mnemonic" });
                    if (tarefa == null)
                    {
                        string plugin = X.FilhoTexto(ta, new[] { "pluginJndiName", "ejbName" });
                        if (plugin != null) tarefa = plugin.Split('.')[0];
                    }
                    if (tarefa == null) continue;
                    tarefa = LimparNome(tarefa);

                    var achadas = new List<KeyValuePair<string, string>>();
                    if (imp != null)
                    {
                        achadas.Add(new KeyValuePair<string, string>("envia", jndi(imp.Elements().FirstOrDefault(e => X.Tag(e) == "to"))));
                        achadas.Add(new KeyValuePair<string, string>("resposta", jndi(imp.Elements().FirstOrDefault(e => X.Tag(e) == "replyto"))));
                    }
                    if (rec != null)
                    {
                        var src = rec.Descendants().FirstOrDefault(e => X.Tag(e) == "jmssource");
                        if (src != null) achadas.Add(new KeyValuePair<string, string>("recebe", jndi(src.Elements().FirstOrDefault(e => X.Tag(e) == "from") ?? src)));
                    }
                    foreach (var a in achadas)
                    {
                        if (a.Value == null) continue;
                        string bruto = a.Value.Trim(), variavel = null, nome = bruto;
                        var mv = Regex.Match(bruto, @"^%\{([^}]+)\}$");
                        if (mv.Success)
                        {
                            variavel = mv.Groups[1].Value;
                            string valor;
                            nome = props.TryGetValue(variavel, out valor) && valor.Trim().Length > 0 ? valor.Trim() : variavel;
                        }
                        List<Fila> lista;
                        if (!m.Filas.TryGetValue(tarefa, out lista)) m.Filas[tarefa] = lista = new List<Fila>();
                        if (!lista.Any(f => f.Sentido == a.Key && f.Nome == nome))
                            lista.Add(new Fila { Sentido = a.Key, Nome = nome, Variavel = variavel });
                    }
                }
            foreach (var l in m.Filas.Values)
                l.Sort((x, y) => PesoSentido(x.Sentido).CompareTo(PesoSentido(y.Sentido)));
        }

        static int PesoSentido(string sentido) { return sentido == "recebe" ? 2 : sentido == "resposta" ? 1 : 0; }

        // ------------------------------------------------------------ processes

        class RegrasProc
        {
            public HashSet<string> Tags, Nao, NomesFim, OrigemNeto;
            public List<string> Xsi, Trans, DestinoFilhoBaixo;
            public Dictionary<string, string> Nos;
            public List<string[]> NosContem;
            public List<string> RefAttr, RefFilho, InicioAttr, InicioFilho, DestAttr, DestFilho, OrigAttr, OrigFilho, RotAttr, RotFilho, DescAttr, DescFilho;
        }

        static RegrasProc LerRegrasProc(Regras r)
        {
            const string s = "processo";
            return new RegrasProc
            {
                Tags = new HashSet<string>(r.ListaBaixo(s, "tags")),
                Xsi = r.ListaBaixo(s, "xsi_types"),
                Nos = r.Mapa(s, "nos"),
                NosContem = r.Pares(s, "nos_contem"),
                Nao = new HashSet<string>(r.ListaBaixo(s, "nao_sao_nos")),
                Trans = r.ListaBaixo(s, "transicao_contem"),
                RefAttr = r.Lista(s, "ref_attr"), RefFilho = r.Lista(s, "ref_filho"),
                InicioAttr = r.Lista(s, "inicio_attr"), InicioFilho = r.Lista(s, "inicio_filho"),
                DestAttr = r.Lista(s, "destino_attr"), DestFilho = r.Lista(s, "destino_filho"),
                DestinoFilhoBaixo = r.ListaBaixo(s, "destino_filho"),
                OrigAttr = r.Lista(s, "origem_attr"), OrigFilho = r.Lista(s, "origem_filho"),
                RotAttr = r.Lista(s, "rotulo_attr"), RotFilho = r.Lista(s, "rotulo_filho"),
                DescAttr = r.Lista(s, "descricao_attr", "description", "displayName"),
                DescFilho = r.Lista(s, "descricao_filho", "description", "displayName"),
                NomesFim = new HashSet<string>(r.ListaBaixo(s, "nomes_de_fim")),
                OrigemNeto = new HashSet<string>(r.ListaBaixo(s, "origem_neto", "activity", "task", "node", "step", "name", "ref")),
            };
        }

        static bool EhProcesso(XElement el, RegrasProc r)
        {
            string t = X.Tag(el);
            if (r.Tags.Contains(t) || r.Xsi.Any(x => X.XsiTipo(el).Contains(x)))
                return el.HasElements && X.NomeDe(el) != null;
            return false;
        }

        static string TipoNo(XElement el, RegrasProc r)
        {
            string t = X.Tag(el);
            if (r.Nao.Contains(t)) return null;
            string tipo;
            if (r.Nos.TryGetValue(t, out tipo)) return tipo;
            foreach (var p in r.NosContem) if (t.Contains(p[0])) return p[1];
            return null;
        }

        static bool EhTransicao(XElement el, RegrasProc r)
        {
            string t = X.Tag(el);
            return X.Contem(t, r.Trans) && !r.Nos.ContainsKey(t);
        }

        static string RefNo(XElement el, RegrasProc r) { return X.Atributo(el, r.RefAttr) ?? X.FilhoTexto(el, r.RefFilho); }

        static KeyValuePair<string, Processo> ExtrairUmProcesso(XElement el, ArquivoXml arq, RegrasProc r)
        {
            string nome = LimparNome(X.NomeDe(el));
            var p = new Processo { Origem = arq.Origem, Detalhes = DetalhesDe(el, arq.Origem) };
            var elemParaNo = new Dictionary<XElement, string>();

            Action<XElement, bool> visitar = null;
            visitar = (pai, dentroDeNo) =>
            {
                foreach (var f in pai.Elements())
                {
                    if (EhProcesso(f, r)) continue;
                    if (EhTransicao(f, r)) continue;
                    string tipo = dentroDeNo ? null : TipoNo(f, r);
                    if (tipo != null)
                    {
                        string ident = X.NomeDe(f) ?? RefNo(f, r);
                        bool folha = !f.HasElements && !f.Attributes().Any(a => !a.IsNamespaceDeclaration);
                        if (ident != null && !folha)
                        {
                            ident = LimparNome(ident);
                            string rf = RefNo(f, r);
                            rf = rf != null ? LimparNome(rf) : null;
                            string id = ident; int n = 2;
                            while (p.Nos.Contains(id)) id = ident + " #" + (n++);
                            p.Nos[id] = new NoProc { Rotulo = ident, Tipo = tipo, Ref = rf, Detalhes = DetalhesDe(f, arq.Origem) };
                            elemParaNo[f] = id;
                            visitar(f, true);
                            continue;
                        }
                    }
                    visitar(f, dentroDeNo);
                }
            };
            visitar(el, false);

            var porBaixo = new Dictionary<string, string>();
            foreach (var k in p.Nos.Keys) if (!porBaixo.ContainsKey(k.ToLowerInvariant())) porBaixo[k.ToLowerInvariant()] = k;
            Func<string, string> resolver = v =>
            {
                if (string.IsNullOrEmpty(v)) return null;
                v = LimparNome(v);
                string k;
                return porBaixo.TryGetValue(v.ToLowerInvariant(), out k) ? k : v;
            };

            Action<XElement> varrer = null;
            varrer = pai =>
            {
                foreach (var f in pai.Elements())
                {
                    if (EhProcesso(f, r)) continue;
                    string t = X.Tag(f);
                    if (EhTransicao(f, r))
                    {
                        string destino = X.Atributo(f, r.DestAttr) ?? X.FilhoTexto(f, r.DestFilho);
                        if (destino == null && !f.HasElements && X.Texto(f).Length > 0 &&
                            (r.DestinoFilhoBaixo.Contains(t) || t == "next" || t == "transition"))
                            destino = X.Texto(f);
                        string origem = X.Atributo(f, r.OrigAttr) ?? X.FilhoTexto(f, r.OrigFilho);
                        string rotNeto = null;
                        if (origem == null)
                            foreach (var de in f.Elements().Where(e => r.OrigFilho.Any(o => o.ToLowerInvariant() == X.Tag(e)) && e.HasElements))
                            {
                                // OSM: <from><activity>Tarefa</activity><status>success</status></from>
                                foreach (var neto in de.Elements())
                                {
                                    string tn = X.Tag(neto), tx = X.Texto(neto);
                                    if (tx.Length == 0) continue;
                                    if (r.OrigemNeto.Contains(tn)) origem = origem ?? tx;
                                    else if (r.RotFilho.Any(o => o.ToLowerInvariant() == tn)) rotNeto = rotNeto ?? tx;
                                }
                                if (origem != null) break;
                            }
                        if (origem == null)
                            foreach (var anc in f.Ancestors())
                            {
                                string id;
                                if (elemParaNo.TryGetValue(anc, out id)) { origem = id; break; }
                                if (anc == el) break;
                            }
                        if (destino != null && origem != null)
                        {
                            string rot = X.Atributo(f, r.RotAttr) ?? X.FilhoTexto(f, r.RotFilho) ?? rotNeto ?? "";
                            if (rot.Length > 0 && LimparNome(rot).ToLowerInvariant() == LimparNome(destino).ToLowerInvariant()) rot = "";
                            p.Arestas.Add(new ArestaProc { Origem = resolver(origem), Destino = resolver(destino), Rotulo = rot });
                            continue;
                        }
                    }
                    varrer(f);
                }
            };
            varrer(el);

            foreach (var a in p.Arestas)
                foreach (var x in new[] { a.Origem, a.Destino })
                    if (!p.Nos.Contains(x))
                    {
                        var det = new Detalhes();
                        det.Set("observação", "referenciado numa transição, sem definição própria");
                        det.Set("arquivo", arq.Origem);
                        p.Nos[x] = new NoProc { Rotulo = x, Tipo = r.NomesFim.Contains(x.ToLowerInvariant()) ? "fim" : "tarefa", Detalhes = det };
                    }

            string inicio = X.Atributo(el, r.InicioAttr) ?? X.FilhoTexto(el, r.InicioFilho);
            p.Inicio = inicio != null ? resolver(inicio) : null;
            string desc = X.Atributo(el, r.DescAttr) ?? X.FilhoTexto(el, r.DescFilho);
            p.Descricao = desc != null && LimparNome(desc) != nome ? desc : null;
            return new KeyValuePair<string, Processo>(nome, p);
        }

        static void ExtrairProcessos(List<ArquivoXml> arquivos, Regras regras, Modelo m)
        {
            var r = LerRegrasProc(regras);
            foreach (var arq in arquivos)
                foreach (var el in arq.Raiz.DescendantsAndSelf().ToList())
                {
                    if (!EhProcesso(el, r)) continue;
                    var kv = ExtrairUmProcesso(el, arq, r);
                    if (kv.Value.Nos.Count == 0) continue;
                    var atual = m.Processos.Get(kv.Key);
                    if (atual != null && atual.Nos.Count + atual.Arestas.Count >= kv.Value.Nos.Count + kv.Value.Arestas.Count) continue;
                    m.Processos[kv.Key] = kv.Value;
                }
        }

        // ------------------------------------------------------------ orquestração

        static string NomeRef(XElement el)
        {
            string v = X.Atributo(el, new[] { "name", "ref", "id", "componentName", "value" });
            if (v != null) return LimparNome(v);
            string t = X.Texto(el);
            if (t.Length > 0) return LimparNome(t);
            v = X.FilhoTexto(el, new[] { "name", "ref", "componentName", "orderComponent", "function" });
            return v != null ? LimparNome(v) : null;
        }

        /// Procura em qualquer nível um elemento cujo nome começa com um dos prefixos (ex.: <from><orderComponent><name>X</name>...)
        /// e devolve o texto da primeira folha dentro dele.
        static string Fundo(XElement el, string[] prefixos)
        {
            foreach (var d in el.Descendants())
            {
                string t = X.Tag(d);
                if (!prefixos.Any(p => t.StartsWith(p))) continue;
                if (!d.HasElements && X.Texto(d).Length > 0) return X.Texto(d);
                string a = X.Atributo(d, new[] { "name", "ref", "component" });
                if (a != null) return a;
                var folha = d.Descendants().FirstOrDefault(x => !x.HasElements && X.Texto(x).Length > 0);
                if (folha != null) return X.Texto(folha);
            }
            return null;
        }

        /// Lado de uma dependência (<from>/<to>): texto direto, <name>, ou <component><name>; <product> indica outro pattern.
        static string Lado(XElement el, List<string> nomes, out string produto)
        {
            produto = null;
            var alvo = new HashSet<string>(nomes.Select(n => n.ToLowerInvariant()));
            foreach (var f in el.Elements())
            {
                if (!alvo.Contains(X.Tag(f))) continue;
                if (X.Texto(f).Length > 0) return X.Texto(f);
                var comp = f.Elements().FirstOrDefault(x => X.Tag(x).Contains("component") || X.Tag(x) == "function");
                var prod = f.Elements().FirstOrDefault(x => X.Tag(x).Contains("product") || X.Tag(x).Contains("pattern"));
                if (prod != null) produto = X.NomeDe(prod) ?? X.Texto(prod);
                if (comp != null) return X.NomeDe(comp) ?? X.Texto(comp);
                string n = X.NomeDe(f);
                if (n != null) return n;
            }
            return null;
        }

        static Dep LerDependencia(XElement el, Regras r)
        {
            var o = r.Lista("orquestracao", "dep_origem");
            var d = r.Lista("orquestracao", "dep_destino");
            var tp = r.Lista("orquestracao", "dep_tipo");
            string produto = null;
            string origem = X.Atributo(el, o) ?? Lado(el, o, out produto) ?? Fundo(el, new[] { "from", "source", "blocking", "predecessor" });
            string ignorar;
            string destino = X.Atributo(el, d) ?? Lado(el, d, out ignorar) ?? Fundo(el, new[] { "to", "target", "waiting", "dependent", "successor" });
            if (origem == null || destino == null) return null;
            string tipo = X.Atributo(el, tp) ?? X.FilhoTexto(el, tp);
            if (tipo == null)
            {
                var espera = el.Elements().FirstOrDefault(x => X.Tag(x).Contains("waitfor"));
                if (espera != null)
                {
                    var st = espera.Elements().FirstOrDefault(x => X.Tag(x) == "state");
                    tipo = st != null ? (X.NomeDe(st) ?? X.Texto(st)) : X.XsiTipo(espera).Replace("waitforconditiontype", "");
                }
            }
            tipo = tipo ?? X.XsiTipo(el);
            return new Dep { Origem = LimparNome(origem), Destino = LimparNome(destino), Tipo = string.IsNullOrEmpty(tipo) ? "" : LimparNome(tipo),
                             Produto = produto != null ? LimparNome(produto) : null };
        }

        static void ExtrairOrquestracao(List<ArquivoXml> arquivos, Regras r, Modelo m)
        {
            const string s = "orquestracao";
            var padraoC = r.ListaBaixo(s, "padrao_contem");
            var compRef = r.ListaBaixo(s, "componente_ref_contem");
            var compDef = r.ListaBaixo(s, "componente_def_contem");
            var compNao = r.ListaBaixo(s, "componente_nao_contem");
            var depC = r.ListaBaixo(s, "dependencia_contem");
            var prodC = r.ListaBaixo(s, "produto_contem");
            var heranca = new HashSet<string>(r.ListaBaixo(s, "padrao_heranca_filho"));
            var modoC = r.ListaBaixo(s, "modo_contem", "fulfillmentmode");
            var compProc = r.ListaBaixo(s, "componente_processo");
            var prodPadraoFilho = r.Lista(s, "produto_padrao_filho");
            var tipoComp = r.Pares(s, "tipo_componente_por_palavra");

            var emPadrao = new HashSet<XElement>();
            Func<string, bool> ehDep = t => X.Contem(t, depC) && !t.EndsWith("dependencies");
            Func<XElement, bool> temOrquestracao = el => el.Descendants().Any(d =>
            {
                string t = X.Tag(d);
                return (X.Contem(t, compRef) && !X.Contem(t, compNao)) || ehDep(t) || X.Contem(t, modoC);
            });

            foreach (var arq in arquivos)
                foreach (var el in arq.Raiz.DescendantsAndSelf().ToList())
                {
                    if (emPadrao.Contains(el)) continue;
                    string t = X.Tag(el);
                    string nomeEl = X.NomeDe(el);

                    // fulfillment pattern (no XML do OSM pode vir como productSpec): tem plano de orquestração dentro
                    if (X.Contem(t, padraoC) && el.HasElements && nomeEl != null && temOrquestracao(el))
                    {
                        string nome = LimparNome(nomeEl);
                        var pad = new Padrao { Origem = arq.Origem, Detalhes = DetalhesDe(el, arq.Origem) };

                        Func<XElement, string> modoDe = d =>
                        {
                            for (var x = d.Parent; x != null; x = x.Parent)
                            {
                                if (X.Contem(X.Tag(x), modoC))
                                {
                                    string nm = X.NomeDe(x) ?? X.FilhoTexto(x, new[] { "mode", "fulfillmentMode", "ref" });
                                    if (nm != null) return LimparNome(nm);
                                }
                                var folhas = x.Elements().Where(c => c != d && X.Contem(X.Tag(c), modoC) &&
                                                                     (X.Texto(c).Length > 0 || X.NomeDe(c) != null)).ToList();
                                if (folhas.Count == 1)
                                    return LimparNome(X.Texto(folhas[0]).Length > 0 ? X.Texto(folhas[0]) : X.NomeDe(folhas[0]));
                                if (x == el) break;
                            }
                            return SemModo;
                        };

                        var dentroDep = new HashSet<XElement>();
                        foreach (var d in el.Descendants())
                        {
                            emPadrao.Add(d);
                            if (dentroDep.Contains(d)) continue;
                            string td = X.Tag(d);
                            if (heranca.Contains(td) && pad.Base == null) { pad.Base = NomeRef(d); continue; }
                            if (X.Contem(td, modoC))
                            {
                                if (!d.HasElements || X.NomeDe(d) != null)
                                {
                                    string mm = LimparNome(X.NomeDe(d) ?? X.Texto(d));
                                    if (!string.IsNullOrEmpty(mm)) pad.Bloco(mm);
                                }
                                continue;
                            }
                            if (ehDep(td) || (X.Tag(d) == "transition" && d.Elements().Any(x => X.Tag(x) == "from")))
                            {
                                foreach (var x in d.Descendants()) dentroDep.Add(x);
                                var dep = LerDependencia(d, r);
                                if (dep != null)
                                {
                                    if (dep.Produto == nome) dep.Produto = null;
                                    pad.Bloco(modoDe(d)).AddDep(dep);
                                }
                                continue;
                            }
                            if (X.Contem(td, compRef) && !X.Contem(td, compNao) && !X.Contem(td, depC))
                            {
                                string nm = NomeRef(d);
                                if (nm != null && nm != nome && !X.Contem(nm.ToLowerInvariant(), modoC))
                                    pad.Bloco(modoDe(d)).AddComp(nm);
                            }
                        }
                        var atual = m.Padroes.Get(nome);
                        if (atual != null && atual.Tamanho >= pad.Tamanho) continue;
                        m.Padroes[nome] = pad;
                        continue;
                    }

                    // produto -> fulfillment pattern (productSpecMapping.xml)
                    if (X.Contem(t, prodC) && el.HasElements)
                    {
                        string padrao = X.FilhoTexto(el, prodPadraoFilho);
                        if (nomeEl != null && padrao != null) m.Produtos[LimparNome(nomeEl)] = LimparNome(padrao);
                        continue;
                    }

                    // fulfillment mode como entidade própria
                    if (X.Contem(t, modoC) && el.HasElements && nomeEl != null)
                    {
                        string mm = LimparNome(nomeEl);
                        if (!m.Modos.Contains(mm)) m.Modos.Add(mm);
                        continue;
                    }

                    // definição de order component (function)
                    if (X.Contem(t, compDef) && el.HasElements && nomeEl != null && !X.Contem(t, compNao))
                    {
                        string nome = LimparNome(nomeEl);
                        string tudo = t + " " + X.XsiTipo(el) + " " + string.Join(" ", el.Descendants().Select(X.Tag));
                        string processo = null;
                        foreach (var d in el.Descendants())
                            if (compProc.Contains(X.Tag(d))) { processo = NomeRef(d); if (processo != null) break; }
                        processo = processo ?? X.Atributo(el, r.Lista(s, "componente_processo"));
                        m.Componentes[nome] = new Componente
                        {
                            Tipo = TipoPorPalavra(tudo, tipoComp) ?? "funcao",
                            Processo = processo != null ? LimparNome(processo) : null,
                            Origem = arq.Origem, Detalhes = DetalhesDe(el, arq.Origem)
                        };
                        continue;
                    }

                    if (ehDep(t))
                    {
                        var dep = LerDependencia(el, r);
                        if (dep != null) m.DepsSoltas.Add(dep);
                    }
                }

            // herança (por fulfillment mode)
            var proprios = new Dictionary<string, Ordem<BlocoModo>>();
            foreach (var kv in m.Padroes.Itens)
            {
                var c = new Ordem<BlocoModo>();
                foreach (var b in kv.Value.Modos.Itens)
                    c[b.Key] = new BlocoModo { Componentes = b.Value.Componentes.ToList(), Deps = b.Value.Deps.ToList() };
                proprios[kv.Key] = c;
            }
            foreach (var kv in m.Padroes.Itens)
            {
                var visto = new HashSet<string> { kv.Key };
                string bas = kv.Value.Base;
                while (bas != null && m.Padroes.Contains(bas) && !visto.Contains(bas))
                {
                    visto.Add(bas);
                    foreach (var b in proprios[bas].Itens)
                    {
                        var alvo = kv.Value.Bloco(b.Key);
                        foreach (var c in b.Value.Componentes) alvo.AddComp(c);
                        foreach (var d in b.Value.Deps) alvo.AddDep(d);
                    }
                    bas = m.Padroes[bas].Base;
                }
            }

            foreach (var p in m.Padroes.Values)
            {
                if (p.Modos.Contains(SemModo) && p.Modos.Count > 1)
                {
                    var geral = p.Modos[SemModo];
                    p.Modos.Remove(SemModo);
                    foreach (var b in p.Modos.Values)
                    {
                        foreach (var c in geral.Componentes) b.AddComp(c);
                        foreach (var d in geral.Deps) b.AddDep(d);
                    }
                }
                if (p.Modos.Count == 0) p.Bloco(SemModo);
                foreach (var b in p.Modos.Itens)
                {
                    foreach (var d in b.Value.Deps) { if (d.Produto == null) b.Value.AddComp(d.Origem); b.Value.AddComp(d.Destino); }
                    if (!m.Modos.Contains(b.Key)) m.Modos.Add(b.Key);
                }
            }

            // ligar function -> process
            var sufixos = r.ListaBaixo(s, "sufixos_ignorados_na_comparacao").OrderByDescending(x => x.Length).ToList();
            Func<string, string> normal = v =>
            {
                v = Regex.Replace(v.ToLowerInvariant(), "[^a-z0-9]", "");
                bool mudou = true;
                while (mudou)
                {
                    mudou = false;
                    foreach (var sf in sufixos)
                        if (v.EndsWith(sf) && v.Length > sf.Length + 2) { v = v.Substring(0, v.Length - sf.Length); mudou = true; }
                    foreach (var pf in new[] { "process", "proc" })
                        if (v.StartsWith(pf) && v.Length > pf.Length + 2) { v = v.Substring(pf.Length); mudou = true; }
                }
                return v;
            };
            var indice = new Dictionary<string, string>();
            foreach (var p in m.Processos.Keys) { string k = normal(p); if (!indice.ContainsKey(k)) indice[k] = p; }

            var todos = new List<string>(m.Componentes.Keys);
            foreach (var p in m.Padroes.Values) foreach (var b in p.Modos.Values) todos.AddRange(b.Componentes);
            foreach (var p in m.Padroes.Values) foreach (var b in p.Modos.Values) foreach (var d in b.Deps) if (d.Produto != null) todos.Add(d.Origem);
            foreach (var d in m.DepsSoltas) { todos.Add(d.Origem); todos.Add(d.Destino); }
            bool porNome = r.Booleano(s, "ligar_componente_ao_processo_por_nome", true);
            foreach (var c in todos.Distinct())
            {
                var info = m.Componentes.Get(c);
                if (info == null) { info = new Componente(); m.Componentes[c] = info; }
                Tarefa via;
                if (info.Processo != null && !m.Processos.Contains(info.Processo) && m.Tarefas.TryGetValue(info.Processo, out via) && via.Subprocesso != null)
                    info.Processo = via.Subprocesso;
                string achado;
                if (info.Processo != null && !m.Processos.Contains(info.Processo) && indice.TryGetValue(normal(info.Processo), out achado))
                    info.Processo = achado;
                if (info.Processo == null && porNome && indice.TryGetValue(normal(c), out achado))
                {
                    info.Processo = achado;
                    info.Inferido = true;
                }
                if (info.Processo == null && porNome)
                {
                    // nome parecido (ex.: DisconnectFunction -> ProcessDisconnectMS), só se houver um candidato
                    string nc = normal(c);
                    if (nc.Length >= 5)
                    {
                        var cand = indice.Where(kv => kv.Key.StartsWith(nc) || nc.StartsWith(kv.Key) && kv.Key.Length >= 5).Select(kv => kv.Value).Distinct().ToList();
                        if (cand.Count == 1) { info.Processo = cand[0]; info.Inferido = true; }
                    }
                }
            }
        }

        // ------------------------------------------------------------ visões

        static string IdVisao(string prefixo, string nome) { return prefixo + ":" + nome; }

        static readonly string[] CamposDescricao = { "description", "displayName", "displayname", "label", "descricao" };

        static string DescricaoDe(Detalhes d)
        {
            if (d == null) return null;
            foreach (var k in CamposDescricao) { string v = d.Get(k); if (!string.IsNullOrWhiteSpace(v)) return v.Trim(); }
            return null;
        }

        /// O que o fluxo é: vem da task de dentro do process (descrição ou nome da task).
        public static string DescricaoProcesso(Modelo m, string processo)
        {
            var p = m.Processos[processo];
            var tarefas = new List<string>();
            foreach (var n in p.Nos.Values)
            {
                if (new[] { "inicio", "fim", "juncao", "divisao", "subprocesso" }.Contains(n.Tipo)) continue;
                string rf = n.Ref ?? n.Rotulo;
                if (m.Processos.Contains(rf)) continue;
                Tarefa info;
                if (!m.Tarefas.TryGetValue(rf, out info)) m.Tarefas.TryGetValue(n.Rotulo, out info);
                string texto = (info != null ? DescricaoDe(info.Detalhes) : null) ?? DescricaoDe(n.Detalhes) ?? rf;
                if (!tarefas.Contains(texto)) tarefas.Add(texto);
            }
            if (tarefas.Count == 1) return tarefas[0];
            if (!string.IsNullOrEmpty(p.Descricao)) return p.Descricao;
            if (tarefas.Count > 0)
                return string.Join(", ", tarefas.Take(4)) + (tarefas.Count > 4 ? " (+" + (tarefas.Count - 4) + ")" : "");
            return null;
        }

        /// Process chamado por um nó: a própria referência, ou o <subprocess><process> da task de subprocesso.
        static string SubprocessoDe(Modelo m, NoProc n)
        {
            if (n.Ref != null && m.Processos.Contains(n.Ref)) return n.Ref;
            Tarefa info;
            if ((m.Tarefas.TryGetValue(n.Ref ?? n.Rotulo, out info) || m.Tarefas.TryGetValue(n.Rotulo, out info)) && info.Subprocesso != null)
            {
                if (m.Processos.Contains(info.Subprocesso)) return info.Subprocesso;
                var achado = m.Processos.Keys.FirstOrDefault(k => string.Equals(k, info.Subprocesso, StringComparison.OrdinalIgnoreCase));
                if (achado != null) return achado;
            }
            return null;
        }

        static string TipoTarefa(Modelo m, NoProc n)
        {
            if (n.Tipo == "tarefa")
            {
                string rf = n.Ref ?? n.Rotulo;
                Tarefa info;
                if (SubprocessoDe(m, n) != null) return "subprocesso";
                if ((m.Tarefas.TryGetValue(rf, out info) || m.Tarefas.TryGetValue(n.Rotulo, out info)) && info.Tipo != null) return info.Tipo;
                if (m.Processos.Contains(rf) && rf != n.Rotulo) return "subprocesso";
            }
            return n.Tipo;
        }

        static List<Fluxo> FluxosDaFuncao(Modelo m, Ordem<Visao> visoes, string processo, int nivel, HashSet<string> vistos)
        {
            var saida = new List<Fluxo>();
            if (vistos.Contains(processo) || nivel > 4) return saida;
            vistos.Add(processo);
            saida.Add(new Fluxo { Nivel = nivel, Nome = processo, Descricao = DescricaoProcesso(m, processo) });
            var v = visoes.Get(IdVisao("processo", processo));
            if (v != null)
                foreach (var n in v.Nos.Values)
                    // subprocessos abrem pela página do process; a caixa da function fica só com o fluxo principal
                    if (n.Link != null && n.Link.StartsWith("processo:") && n.Tipo != "subprocesso")
                        saida.AddRange(FluxosDaFuncao(m, visoes, n.Link.Substring(9), nivel + 1, vistos));
            return saida;
        }

        /// Dados para a aba "Fluxo de um pedido": por fulfillment mode, as functions e dependências de cada pattern,
        /// e para cada function os fluxos (process - descrição).
        public static Dictionary<string, object> DadosSimulacao(Modelo m, Ordem<Visao> visoes, ICollection<string> soEstes = null)
        {
            var modos = new Dictionary<string, object>();
            var funcoes = new Dictionary<string, object>();
            foreach (var modo in m.Modos)
            {
                var pats = new Dictionary<string, object>();
                foreach (var kv in m.Padroes.Itens)
                {
                    var b = kv.Value.Modos.Get(modo);
                    if (b == null || b.Componentes.Count == 0) continue;
                    if (soEstes != null && soEstes.Count > 0 && !soEstes.Contains(IdVisao("padrao", modo + "|" + kv.Key))) continue;
                    pats[kv.Key] = new Dictionary<string, object>
                    {
                        { "f", b.Componentes.ToList() },
                        { "d", b.Deps.Select(d => new object[] { d.Produto, d.Origem, d.Destino, d.Tipo == "completed" ? "" : (d.Tipo ?? "") }).ToList() }
                    };
                    foreach (var c in b.Componentes)
                    {
                        if (funcoes.ContainsKey(c)) continue;
                        var info = m.Componentes.Get(c) ?? new Componente();
                        string proc = info.Processo != null && m.Processos.Contains(info.Processo) ? info.Processo : null;
                        var fl = proc != null ? FluxosDaFuncao(m, visoes, proc, 0, new HashSet<string>()) : new List<Fluxo>();
                        funcoes[c] = new Dictionary<string, object>
                        {
                            { "p", proc }, { "inf", info.Inferido },
                            { "fl", fl.Select(x => new object[] { x.Nivel, x.Nome + (x.Descricao != null ? " - " + x.Descricao : "") }).ToList() }
                        };
                    }
                }
                if (pats.Count > 0) modos[modo] = pats;
            }
            return new Dictionary<string, object> { { "modos", modos }, { "fn", funcoes } };
        }

        public static Ordem<Visao> MontarVisoes(Modelo m)
        {
            var visoes = new Ordem<Visao>();

            // processes (página técnica, opcional na saída)
            foreach (var kv in m.Processos.Itens)
            {
                string nome = kv.Key; var p = kv.Value;
                var v = new Visao(IdVisao("processo", nome), nome, "Processes", "TB", "Process " + nome);
                foreach (var nk in p.Nos.Itens)
                {
                    var n = nk.Value;
                    string tipo = TipoTarefa(m, n);
                    var det = n.Detalhes.Copia();
                    if (n.Ref != null && n.Ref != n.Rotulo) det.Set("referência", n.Ref);
                    Tarefa info;
                    if (m.Tarefas.TryGetValue(n.Ref ?? n.Rotulo, out info))
                        foreach (var d in info.Detalhes) det.SetSeVazio("task." + d.Key, d.Value);
                    string alvo = SubprocessoDe(m, n) ?? (tipo == "subprocesso" ? n.Rotulo : null);
                    if (alvo != null && alvo != n.Rotulo) det.SetSeVazio("abre o process", alvo);
                    string link = (alvo != null && m.Processos.Contains(alvo) && alvo != nome) ? IdVisao("processo", alvo) : null;
                    List<Fila> filas;
                    if (!m.Filas.TryGetValue(n.Ref ?? n.Rotulo, out filas)) m.Filas.TryGetValue(n.Rotulo, out filas);
                    if (filas != null)
                        foreach (var fl in Enumerable.Reverse(filas))
                            det.Insert(0, new KeyValuePair<string, string>(fl.Sentido == "envia" ? "fila: envia para" : fl.Sentido == "resposta" ? "fila: resposta em" : "fila: recebe de",
                                                                      fl.Nome + (fl.Variavel != null ? "   (%{" + fl.Variavel + "})" : "")));
                    var novo = v.AddNo(nk.Key, n.Rotulo, tipo, det, link);
                    // na caixa: filas de envio/recebimento (a fila de resposta padrão do OSM fica só nos detalhes)
                    if (filas != null) novo.Extras.AddRange(filas.Where(fl => !(fl.Sentido == "resposta" && fl.Variavel == "DEFAULT_RESPONSE_QUEUE")).Select(fl => fl.Texto));
                }
                bool temInicio = v.Nos.Values.Any(n => n.Tipo == "inicio");
                foreach (var a in p.Arestas) v.Ligar(a.Origem, a.Destino, a.Rotulo);
                if (!temInicio && v.Nos.Count > 0)
                {
                    var entradas = new HashSet<string>(v.Arestas.Select(a => a.Destino));
                    var primeiros = new List<string>();
                    if (p.Inicio != null && v.Nos.Contains(p.Inicio)) primeiros.Add(p.Inicio);
                    else if (v.Arestas.Count > 0)
                        primeiros = v.Nos.Keys.Where(k => !entradas.Contains(k) && v.Arestas.Any(a => a.Origem == k)).ToList();
                    if (primeiros.Count > 0)
                    {
                        v.AddNo("__inicio__", "Início", "inicio");
                        v.Nos.PrimeiroLugar("__inicio__");
                        foreach (var k in primeiros) v.Ligar("__inicio__", k);
                    }
                }
                visoes[v.Id] = v;
            }

            var produtosPorPadrao = new Dictionary<string, List<string>>();
            foreach (var kv in m.Produtos.Itens)
            {
                if (!produtosPorPadrao.ContainsKey(kv.Value)) produtosPorPadrao[kv.Value] = new List<string>();
                produtosPorPadrao[kv.Value].Add(kv.Key);
            }

            // fulfillment mode > pattern > functions em ordem > fluxos (processes) de cada function
            var padroesVisoes = new List<Visao>();
            foreach (var modo in m.Modos)
                foreach (var kv in m.Padroes.Itens)
                {
                    string nome = kv.Key; var p = kv.Value;
                    var b = p.Modos.Get(modo);
                    if (b == null || b.Componentes.Count == 0) continue;
                    var v = new Visao(IdVisao("padrao", modo + "|" + nome), nome, "Fulfillment mode: " + modo, "LR",
                                      modo + " › " + nome + " · functions na ordem de execução e os fluxos (processes) de cada uma");
                    v.Modo = modo; v.Padrao = nome;
                    // chaves: functions do pattern pelo nome; as que vêm de outros patterns ficam juntas numa caixa por destino ("ext:>Destino")
                    Func<Dep, string> chaveOrigem = d => d.Produto != null ? "ext:>" + d.Destino : d.Origem;
                    var chaves = b.Componentes.ToList();
                    foreach (var d in b.Deps) { string k = chaveOrigem(d); if (chaves.Contains(d.Destino) && !chaves.Contains(k)) chaves.Add(k); }
                    var depsChave = new List<Dep>();
                    foreach (var d in b.Deps.Where(d => chaves.Contains(d.Destino)))
                    {
                        var nd = new Dep { Origem = chaveOrigem(d), Destino = d.Destino, Tipo = d.Tipo == "completed" ? "" : d.Tipo };
                        if (!depsChave.Any(x => x.Igual(nd))) depsChave.Add(nd);
                    }
                    var colunas = Layout.OrdemFuncoes(chaves, depsChave);
                    var internosCol = b.Componentes.Select(c => colunas[c]).Distinct().OrderBy(x => x).ToList();
                    var comp = new Composta { Deps = depsChave };
                    foreach (var k in chaves.OrderBy(x => colunas[x]).ThenBy(x => x.StartsWith("ext:") ? 1 : 0).ThenBy(x => chaves.IndexOf(x)))
                    {
                        if (k.StartsWith("ext:>"))
                        {
                            string alvo = k.Substring(5);
                            var origens = b.Deps.Where(d => d.Produto != null && d.Destino == alvo).Select(d => d.Produto + " › " + d.Origem).Distinct().ToList();
                            var dx = new Detalhes();
                            dx.Set("libera", alvo);
                            dx.Set("fulfillment mode", modo);
                            for (int i = 0; i < origens.Count; i++) dx.Set("aguarda " + (i + 1), origens[i]);
                            comp.Funcoes.Add(new Funcao
                            {
                                Chave = k, Nome = "Aguarda de outros patterns", Passo = 0, Coluna = colunas[k], Externo = true,
                                Produto = origens.Count + " function(s)", Detalhes = dx, ExtItens = origens
                            });
                            continue;
                        }
                        string c = k;
                        var info = m.Componentes.Get(c) ?? new Componente();
                        string proc = info.Processo != null && m.Processos.Contains(info.Processo) ? info.Processo : null;
                        int passo = internosCol.IndexOf(colunas[k]) + 1;
                        var det = new Detalhes();
                        det.Set("passo", passo.ToString());
                        det.Set("fulfillment mode", modo);
                        det.Set("fulfillment pattern", nome);
                        det.Set("process", proc != null ? proc + (info.Inferido ? " (ligado pelo nome, conferir)" : "") : "não encontrado no .par");
                        var antes = b.Deps.Where(d => d.Destino == c).Select(d => d.Produto != null ? d.Produto + " › " + d.Origem : d.Origem).Distinct().ToList();
                        if (antes.Count > 0) det.Set("aguarda", string.Join(", ", antes));
                        det.AddRange(info.Detalhes);
                        comp.Funcoes.Add(new Funcao
                        {
                            Chave = k, Nome = c, Passo = passo, Coluna = colunas[k], Processo = proc, Inferido = info.Inferido, Tipo = info.Tipo ?? "funcao",
                            Detalhes = det, Link = proc != null ? IdVisao("processo", proc) : null,
                            Fluxos = proc != null ? FluxosDaFuncao(m, visoes, proc, 0, new HashSet<string>()) : new List<Fluxo>()
                        });
                    }
                    v.Composta = comp;
                    padroesVisoes.Add(v);
                }

            if (m.DepsSoltas.Count > 0)
            {
                var v = new Visao("dependencias", "Dependências fora de fulfillment pattern", "Visão geral", "LR");
                foreach (var d in m.DepsSoltas)
                {
                    foreach (var c in new[] { d.Origem, d.Destino })
                    {
                        var info = m.Componentes.Get(c) ?? new Componente();
                        string link = info.Processo != null && m.Processos.Contains(info.Processo) ? IdVisao("processo", info.Processo) : null;
                        v.AddNo(c, c, info.Tipo ?? "funcao", info.Detalhes.Copia(), link);
                    }
                    v.Ligar(d.Origem, d.Destino, d.Tipo);
                }
                visoes[v.Id] = v;
            }

            var geral = new Visao("geral", "Visão geral", "Visão geral", "LR",
                                  "Fulfillment mode → fulfillment pattern. Clique duas vezes num pattern para ver as functions e os fluxos.");
            if (padroesVisoes.Count > 0)
            {
                foreach (var v in padroesVisoes)
                {
                    var dm = new Detalhes(); dm.Set("fulfillment mode", v.Modo);
                    geral.AddNo("modo:" + v.Modo, v.Modo, "modo", dm);
                    var p = m.Padroes[v.Padrao];
                    var det = new Detalhes();
                    det.Set("fulfillment mode", v.Modo);
                    det.Set("functions", v.Composta.Funcoes.Count(f => !f.Externo).ToString());
                    List<string> prods;
                    if (produtosPorPadrao.TryGetValue(v.Padrao, out prods)) det.Set("produtos", string.Join(", ", prods));
                    if (p.Base != null) det.Set("herda de", p.Base);
                    det.AddRange(p.Detalhes);
                    geral.AddNo("pad:" + v.Id, v.Padrao, "padrao", det, v.Id);
                    geral.Ligar("modo:" + v.Modo, "pad:" + v.Id);
                }
                int semPadrao = m.Produtos.Values.Count(x => !m.Padroes.Contains(x));
                if (semPadrao > 0) m.Avisos.Add(semPadrao + " produto(s) apontam para fulfillment patterns que não estão nos .par lidos.");
                if (m.Modos.Count == 1 && m.Modos[0] == SemModo)
                    m.Avisos.Add("Não identifiquei os fulfillment modes nos patterns. Use \"Inspecionar estrutura\" para ajustar.");
                foreach (var v in padroesVisoes) visoes[v.Id] = v;
            }
            else
            {
                foreach (var nome in m.Processos.Keys)
                    geral.AddNo("proc:" + nome, nome, "processo", m.Processos[nome].Detalhes.Copia(), IdVisao("processo", nome));
                foreach (var v in visoes.Values.Where(x => x.Id.StartsWith("processo:")))
                    foreach (var n in v.Nos.Values)
                        if (n.Link != null && n.Link.StartsWith("processo:"))
                            geral.Ligar("proc:" + v.Titulo, "proc:" + n.Link.Substring(9), "subprocess");
                geral.Descricao = "Nenhum fulfillment pattern encontrado: mostrando os processes e os subprocesses entre eles.";
            }

            var final = new Ordem<Visao>();
            final["geral"] = geral;
            foreach (var v in visoes.Values.Where(x => x.Id.StartsWith("padrao:"))) final[v.Id] = v;
            foreach (var v in visoes.Values.Where(x => x.Id == "dependencias")) final[v.Id] = v;
            foreach (var v in visoes.Values.Where(x => x.Id.StartsWith("processo:"))) final[v.Id] = v;
            return final;
        }

        public static Modelo Extrair(List<ArquivoXml> arquivos, Regras regras)
        {
            var m = new Modelo();
            ExtrairTarefas(arquivos, regras, m);
            ExtrairProcessos(arquivos, regras, m);
            ExtrairFilas(arquivos, m);
            ExtrairOrquestracao(arquivos, regras, m);
            if (m.Padroes.Count == 0)
                m.Avisos.Add(m.Processos.Count > 0
                    ? "Não encontrei fulfillment patterns nestes .par. Se a orquestração (patterns / product specs) fica em outro cartridge, adicione esse .par também. Se não, use \"Inspecionar estrutura\" e mande o relatório."
                    : "Não reconheci processes nem fulfillment patterns. Use \"Inspecionar estrutura\" e mande o relatório.");
            var usadas = new HashSet<string>(m.Padroes.Values.SelectMany(p => p.Modos.Values).SelectMany(b => b.Componentes));
            var semProc = m.Componentes.Itens.Where(kv => kv.Value.Processo == null && usadas.Contains(kv.Key)).Select(kv => kv.Key).ToList();
            if (m.Padroes.Count > 0 && semProc.Count > 0)
                m.Avisos.Add(semProc.Count + " function(s) sem process ligado: " + string.Join(", ", semProc.Take(12)) + (semProc.Count > 12 ? " ..." : ""));
            var inferidos = m.Componentes.Itens.Where(kv => kv.Value.Inferido).Select(kv => kv.Key).ToList();
            if (inferidos.Count > 0)
                m.Avisos.Add(inferidos.Count + " function(s) ligadas ao process pelo nome (conferir): " + string.Join(", ", inferidos.Take(12)) + (inferidos.Count > 12 ? " ..." : ""));
            return m;
        }
    }
}
