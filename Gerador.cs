// Junta tudo: lê os .par, monta o modelo, filtra os fluxos escolhidos e grava as saídas.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace OsmFluxos
{
    public class Carga
    {
        public List<string> Caminhos;
        public Modelo Modelo;
        public Ordem<Visao> Visoes;
        public List<string> AvisosLeitura;
        public List<InfoCartridge> Versoes = new List<InfoCartridge>();
        public string ResumoVersoes { get { return string.Join(" | ", Versoes.Select(v => v.Resumo)); } }
    }

    /// Opções extras da página HTML: comparar com um .par anterior e/ou ler o histórico de um repositório.
    public class Extras
    {
        public string ParAnterior, Repositorio;
    }

    public class ItemFluxo
    {
        public string Id, Tipo, Titulo, Modo, Nome;
        public int Qtd;
    }

    public static class Gerador
    {
        public static readonly string[] Formatos = { "html", "drawio" };

        public static string NomeArquivo(string texto)
        {
            texto = Regex.Replace(texto ?? "", "[\\\\/:*?\"<>|]+", "_").Trim(' ', '.');
            if (texto.Length > 120) texto = texto.Substring(0, 120);
            return texto.Length > 0 ? texto : "fluxo";
        }

        public static Carga Carregar(List<string> caminhos, Regras regras, Action<string> log)
        {
            log("Lendo " + caminhos.Count + " arquivo(s)...");
            var avisos = new List<string>();
            var arquivos = Leitor.LerVarios(caminhos, avisos);
            log("  " + arquivos.Count + " XML encontrados.");
            var m = Extrator.Extrair(arquivos, regras);
            log("  " + m.Padroes.Count + " fulfillment pattern(s), " + m.Modos.Count + " fulfillment mode(s), " + m.Componentes.Count + " function(s), " +
                m.Processos.Count + " process(es), " + m.Tarefas.Count + " task(s).");
            var carga = new Carga { Caminhos = caminhos.ToList(), Modelo = m, Visoes = Extrator.MontarVisoes(m), AvisosLeitura = avisos,
                                    Versoes = caminhos.Select(InfoCartridge.Ler).ToList() };
            foreach (var v in carga.Versoes) log("  Cartridge: " + v.Resumo);
            return carga;
        }

        public static List<ItemFluxo> ListarFluxos(Carga c)
        {
            var modos = c.Modelo.Modos;
            var lista = c.Visoes.Values.Where(v => v.Id.StartsWith("padrao:"))
                .Select(v => new ItemFluxo { Id = v.Id, Tipo = "Pattern", Titulo = v.Modo + " › " + v.Titulo, Modo = v.Modo, Nome = v.Titulo, Qtd = v.Composta.Funcoes.Count(f => !f.Externo) })
                .OrderBy(i => modos.IndexOf(i.Titulo.Split(new[] { " › " }, StringSplitOptions.None)[0])).ThenBy(i => i.Titulo, StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (lista.Count == 0)   // sem patterns: os processes viram os fluxos
                lista = c.Visoes.Values.Where(v => v.Id.StartsWith("processo:"))
                    .Select(v => new ItemFluxo { Id = v.Id, Tipo = "Process", Titulo = v.Titulo, Nome = v.Titulo, Qtd = v.Nos.Values.Count(n => n.Id != "__inicio__") })
                    .OrderBy(i => i.Titulo, StringComparer.OrdinalIgnoreCase).ToList();
            return lista;
        }

        /// Cópia das visões sem as caixas de dependências de outros patterns.
        static Ordem<Visao> SemExternos(Ordem<Visao> visoes)
        {
            var saida = new Ordem<Visao>();
            foreach (var v in visoes.Values)
            {
                if (v.Composta == null || !v.Composta.Funcoes.Any(f => f.Externo)) { saida[v.Id] = v; continue; }
                var c = new Visao(v.Id, v.Titulo, v.Grupo, v.Direcao, v.Descricao) { Modo = v.Modo, Padrao = v.Padrao };
                var internas = v.Composta.Funcoes.Where(f => !f.Externo).ToList();
                var chaves = new HashSet<string>(internas.Select(f => f.Chave));
                c.Composta = new Composta { Funcoes = internas, Deps = v.Composta.Deps.Where(d => chaves.Contains(d.Origem) && chaves.Contains(d.Destino)).ToList() };
                // recalcula as colunas só com as functions do pattern
                var col = Layout.OrdemFuncoes(internas.Select(f => f.Chave).ToList(), c.Composta.Deps);
                var copia = internas.Select(f => new Funcao
                {
                    Chave = f.Chave, Nome = f.Nome, Processo = f.Processo, Tipo = f.Tipo, Link = f.Link, Produto = f.Produto, Passo = col[f.Chave],
                    Coluna = col[f.Chave], Inferido = f.Inferido, Detalhes = f.Detalhes, Fluxos = f.Fluxos
                }).OrderBy(f => f.Coluna).ToList();
                c.Composta.Funcoes = copia;
                saida[c.Id] = c;
            }
            return saida;
        }

        public static Ordem<Visao> Filtrar(Ordem<Visao> visoes, List<string> escolhidos, bool relacionados, bool geralSempre)
        {
            var manter = escolhidos.Where(visoes.Contains).ToList();
            if (relacionados)
                for (int k = 0; k < manter.Count; k++)
                    foreach (var link in visoes[manter[k]].Links())
                        if (visoes.Contains(link) && !manter.Contains(link) && link != "geral") manter.Add(link);
            var conjunto = new HashSet<string>(manter);
            var saida = new Ordem<Visao>();
            var geral = visoes.Get("geral");
            if (geral != null && (geralSempre || escolhidos.Count > 1))
            {
                var g = new Visao("geral", geral.Titulo, geral.Grupo, geral.Direcao, geralSempre ? geral.Descricao : "Só os fluxos escolhidos.");
                foreach (var n in geral.Nos.Values) if (n.Link != null && conjunto.Contains(n.Link)) g.Nos[n.Id] = n;
                foreach (var a in geral.Arestas)
                    if (g.Nos.Contains(a.Destino) && !g.Nos.Contains(a.Origem) && (a.Origem.StartsWith("modo:") || a.Origem.StartsWith("prod:")))
                        g.Nos[a.Origem] = geral.Nos[a.Origem];
                g.Arestas = geral.Arestas.Where(a => g.Nos.Contains(a.Origem) && g.Nos.Contains(a.Destino)).ToList();
                if (g.Nos.Count > 0) saida["geral"] = g;
            }
            foreach (var v in visoes.Values) if (conjunto.Contains(v.Id)) saida[v.Id] = v;
            return saida;
        }

        public class Preparado
        {
            public List<Desenho> Desenhos;
            public List<string> Avisos;
            public string Inicial;
        }

        /// Filtra os fluxos escolhidos e calcula os desenhos. Sem escolha = todos os fluxos (patterns; processes só se não houver patterns).
        public static Preparado Preparar(Carga carga, List<string> escolhidos, bool paginasProcess, bool mostrarExternos, Action<string> log)
        {
            var visoes = carga.Visoes;
            string inicial = null;
            if (escolhidos == null || escolhidos.Count == 0)
            {
                var todos = ListarFluxos(carga).Select(i => i.Id).ToList();
                if (visoes.Contains("dependencias")) todos.Add("dependencias");
                visoes = Filtrar(visoes, todos, paginasProcess, true);
            }
            else
            {
                visoes = Filtrar(visoes, escolhidos, paginasProcess, false);
                inicial = escolhidos[0];
            }
            if (!mostrarExternos) visoes = SemExternos(visoes);
            var geralV = visoes.Get("geral");
            if (geralV != null && carga.Versoes.Count > 0)
            {
                var g2 = new Visao(geralV.Id, geralV.Titulo, geralV.Grupo, geralV.Direcao, carga.ResumoVersoes) { Nos = geralV.Nos, Arestas = geralV.Arestas };
                visoes["geral"] = g2;
            }
            var desenhos = visoes.Values.Where(v => !v.Vazia).Select(Layout.Calcular).ToList();
            foreach (var d in desenhos)   // sem a página de destino, o elemento não leva link
            {
                d.Rodape = carga.Versoes.Count > 0 ? carga.ResumoVersoes : null;
                foreach (var n in d.Nos.Values) if (n.Link != null && !visoes.Contains(n.Link)) n.Link = null;
                foreach (var g in d.Grupos.Values) if (g.Link != null && !visoes.Contains(g.Link)) g.Link = null;
            }
            var avisos = carga.Modelo.Avisos.ToList();
            if (carga.AvisosLeitura.Count > 0)
                avisos.Add(carga.AvisosLeitura.Count + " arquivo(s) do .par não foram lidos (XML de automação; não afetam o fluxograma).");
            return new Preparado { Desenhos = desenhos, Avisos = avisos, Inicial = inicial };
        }

        static void SalvarHtml(Carga carga, Preparado p, string caminho, string nome, List<string> escolhidos, Extras extras, Action<string> log)
        {
            object comparacao = null, historico = null;
            if (extras != null && !string.IsNullOrWhiteSpace(extras.ParAnterior))
            {
                if (File.Exists(extras.ParAnterior) || Directory.Exists(extras.ParAnterior))
                {
                    var anterior = Carregar(new List<string> { extras.ParAnterior }, Regras.Carregar(), s => log("  [anterior] " + s.Trim()));
                    comparacao = Comparacao.Comparar(carga, anterior, log);
                }
                else log("  Comparação: o .par anterior não foi encontrado (" + extras.ParAnterior + ").");
            }
            if (extras != null && !string.IsNullOrWhiteSpace(extras.Repositorio))
            {
                // processes com página no arquivo -> nomes dos arquivos que os descrevem (process, tasks e XQuery)
                var u = Unidades.Ler(carga.Caminhos);
                var procs = new Dictionary<string, HashSet<string>>();
                foreach (var d in p.Desenhos.Where(x => x.Visao.Id.StartsWith("processo:")))
                {
                    string pn = d.Visao.Id.Substring(9);
                    var pr = carga.Modelo.Processos.Get(pn);
                    var nomes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    if (pr != null)
                        foreach (var n in pr.Nos.Values.Where(n => n.Ref != null))
                        {
                            nomes.Add(n.Ref);
                            HashSet<string> sc;
                            if (u.ScriptsDaTarefa.TryGetValue(n.Ref, out sc)) foreach (var s in sc) nomes.Add(s.Split('/').Last());
                        }
                    procs[pn] = nomes;
                }
                if (procs.Count == 0) log("  Histórico: marque \"Incluir a página de cada process\" para ver o histórico de cada process.");
                else historico = Historico.Ler(extras.Repositorio, procs, log);
            }
            Html.Gerar(p.Desenhos, caminho, "Flowchart - " + nome, nome + " · gerado em " + DateTime.Now.ToString("dd/MM/yyyy HH:mm"), p.Avisos, p.Inicial,
                       Extrator.DadosSimulacao(carga.Modelo, carga.Visoes, escolhidos), carga.Versoes.Select(v => v.Resumo).ToList(), comparacao, historico);
        }

        /// Gera UM arquivo (formato "html" ou "drawio") exatamente no caminho escolhido pelo usuário.
        public static string GerarArquivo(Carga carga, string caminho, string formato, List<string> escolhidos, bool paginasProcess,
                                          bool mostrarExternos, Action<string> log, Extras extras = null)
        {
            var p = Preparar(carga, escolhidos, paginasProcess, mostrarExternos, log);
            if (p.Desenhos.Count == 0)
            {
                log("Nada para desenhar. Use \"Inspecionar estrutura\" e mande o relatório para ajustar as regras.");
                return null;
            }
            log("  " + p.Desenhos.Count + " desenho(s) montados.");
            string pasta = Path.GetDirectoryName(caminho);
            if (!string.IsNullOrEmpty(pasta)) Directory.CreateDirectory(pasta);
            string nome = Path.GetFileNameWithoutExtension(caminho);
            if (formato == "html") SalvarHtml(carga, p, caminho, nome, escolhidos, extras, log);
            else if (extras != null && (!string.IsNullOrWhiteSpace(extras.ParAnterior) || !string.IsNullOrWhiteSpace(extras.Repositorio)))
                log("  (A comparação de versões e o histórico aparecem só na página HTML.)");
            else Drawio.Gerar(p.Desenhos, caminho);
            foreach (var a in p.Avisos) log("  Aviso: " + a);
            return caminho;
        }

        /// Gera as saídas numa pasta (usado pela linha de comando). Sem escolha = todos os fluxos.
        public static string Gerar(Carga carga, string pastaSaida, string nome, ICollection<string> formatos, List<string> escolhidos,
                                   bool paginasProcess, Action<string> log, bool mostrarExternos = true)
        {
            var p = Preparar(carga, escolhidos, paginasProcess, mostrarExternos, log);
            var m = carga.Modelo;
            var avisos = p.Avisos;
            if (p.Desenhos.Count == 0)
            {
                log("Nada para desenhar. Use \"Inspecionar estrutura\" e mande o relatório para ajustar as regras.");
                return null;
            }
            if (escolhidos != null && escolhidos.Count > 0)
                log("  Gerando " + p.Desenhos.Count + " fluxo(s) a partir de " + escolhidos.Count + " escolhido(s).");

            string bas = NomeArquivo(nome);
            string destino = Path.Combine(pastaSaida, bas);
            Directory.CreateDirectory(destino);
            if (formatos.Contains("html"))
            {
                SalvarHtml(carga, p, Path.Combine(destino, bas + ".html"), nome, escolhidos, null, log);
                log("  HTML pronto.");
            }
            if (formatos.Contains("drawio"))
            {
                Drawio.Gerar(p.Desenhos, Path.Combine(destino, bas + ".drawio"));
                log("  draw.io pronto.");
            }
            var rel = new StringBuilder("Flowchart - " + nome + "\r\nArquivos lidos:\r\n");
            foreach (var c in carga.Caminhos) rel.Append("  " + c + "\r\n");
            rel.Append("\r\nVersão dos cartridges:\r\n");
            foreach (var v in carga.Versoes) rel.Append("  " + v.Resumo + "\r\n");
            rel.Append("\r\nFulfillment modes: " + string.Join(", ", m.Modos) + "\r\nFulfillment patterns: " + m.Padroes.Count +
                       "\r\nFunctions: " + m.Componentes.Count + "\r\nProcesses: " + m.Processos.Count + "\r\nTasks: " + m.Tarefas.Count + "\r\n");
            if (avisos.Count > 0) { rel.Append("\r\nAvisos:\r\n"); foreach (var a in avisos) rel.Append("  - " + a + "\r\n"); }
            if (carga.AvisosLeitura.Count > 0) { rel.Append("\r\nArquivos não lidos:\r\n"); foreach (var a in carga.AvisosLeitura) rel.Append("  " + a + "\r\n"); }
            rel.Append("\r\nFunctions e processes ligados:\r\n");
            foreach (var kv in m.Componentes.Itens)
                rel.Append("  " + kv.Key + " -> " + (kv.Value.Processo ?? "(sem process)") + (kv.Value.Inferido ? " (pelo nome)" : "") + "\r\n");
            File.WriteAllText(Path.Combine(destino, "relatorio.txt"), rel.ToString(), new UTF8Encoding(true));
            foreach (var a in avisos) log("  Aviso: " + a);
            return destino;
        }

        public static string Inspecionar(List<string> caminhos, string pastaSaida, bool exemplos, Action<string> log)
        {
            return InspecionarPara(caminhos, Path.Combine(pastaSaida, "estrutura do cartridge.txt"), exemplos, log);
        }

        public static string InspecionarPara(List<string> caminhos, string arquivo, bool exemplos, Action<string> log)
        {
            var avisos = new List<string>();
            var arquivos = Leitor.LerVarios(caminhos, avisos);
            string texto = "Versão: " + string.Join(" | ", caminhos.Select(cam => InfoCartridge.Ler(cam).Resumo)) + Environment.NewLine + Environment.NewLine
                           + Inspetor.GerarRelatorio(arquivos, avisos, exemplos);
            string pasta = Path.GetDirectoryName(arquivo);
            if (!string.IsNullOrEmpty(pasta)) Directory.CreateDirectory(pasta);
            File.WriteAllText(arquivo, texto, new UTF8Encoding(true));
            log("Relatório de estrutura salvo em " + arquivo);
            return arquivo;
        }
    }
}
