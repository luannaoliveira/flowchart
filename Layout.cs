// Layout em camadas (Sugiyama simplificado) e o layout das visões de pattern (functions em colunas com os fluxos dentro).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace OsmFluxos
{
    public struct P
    {
        public double X, Y;
        public P(double x, double y) { X = x; Y = y; }
    }

    public interface ICaixa { double X { get; } double Y { get; } double W { get; } double H { get; } }

    public class NoDesenho : ICaixa
    {
        public string Id, Rotulo, Tipo, Link;
        public List<string> Linhas;
        public List<string> Extras = new List<string>();   // filas da task, em letra menor
        public Detalhes Detalhes;
        public double x, y, w, h;
        public int Nivel;
        public double X { get { return x; } }
        public double Y { get { return y; } }
        public double W { get { return w; } }
        public double H { get { return h; } }
        public double Cx { get { return x + w / 2; } }
        public double Cy { get { return y + h / 2; } }
    }

    public class GrupoDesenho : ICaixa
    {
        public string Id, Rotulo, Subtitulo, Tipo, Link;
        public int Passo, Coluna;
        public bool Externo, SemSelo;
        public Detalhes Detalhes;
        public double x, y, w, h;
        public double X { get { return x; } }
        public double Y { get { return y; } }
        public double W { get { return w; } }
        public double H { get { return h; } }
    }

    public class ArestaDesenho
    {
        public string Origem, Destino, Rotulo = "", Estilo = "";
        public List<P> Pontos = new List<P>();
        public P? PosRotulo;
        public bool Volta;
        public bool? Lr;
    }

    public class Desenho
    {
        public Visao Visao;
        public Ordem<NoDesenho> Nos = new Ordem<NoDesenho>();
        public Ordem<GrupoDesenho> Grupos = new Ordem<GrupoDesenho>();
        public List<ArestaDesenho> Arestas = new List<ArestaDesenho>();
        public double Largura, Altura;
        public string Rodape;   // versão do(s) cartridge(s), mostrada no pé de cada desenho
        public ICaixa Caixa(string id) { return (ICaixa)Nos.Get(id) ?? Grupos.Get(id); }
    }

    public static class Layout
    {
        public const double LarguraChar = 7.4, AlturaLinha = 16;
        const int MaxChars = 26;
        const double GapNo = 36, GapCamada = 70, Margem = 40;

        // ------------------------------------------------------------ texto

        public static List<string> Quebrar(string texto, int maximo = MaxChars)
        {
            texto = texto ?? "";
            if (texto.Length <= maximo) return new List<string> { texto };
            var pedacos = Regex.Matches(texto, @"[A-Z]?[a-z0-9]+|[A-Z]+(?![a-z])|[^A-Za-z0-9]+|.").Cast<Match>().Select(mm => mm.Value);
            var linhas = new List<string>();
            string atual = "";
            foreach (var p in pedacos)
            {
                if (atual.Length + p.Length > maximo && atual.Length > 0) { linhas.Add(atual); atual = p.Trim().Length > 0 ? p.TrimStart() : ""; }
                else atual += p;
                while (atual.Length > maximo) { linhas.Add(atual.Substring(0, maximo)); atual = atual.Substring(maximo); }
            }
            if (atual.Length > 0) linhas.Add(atual);
            if (linhas.Count > 6) { linhas = linhas.Take(5).ToList(); linhas.Add("…"); }
            return linhas;
        }

        /// Quebra por palavras (para "Nome - descrição").
        public static List<string> QuebrarPalavras(string texto, int maximo)
        {
            var linhas = new List<string>();
            var atual = new StringBuilder();
            foreach (var palavra in texto.Split(' '))
            {
                string p = palavra;
                while (p.Length > maximo)
                {
                    if (atual.Length > 0) { linhas.Add(atual.ToString()); atual.Clear(); }
                    linhas.Add(p.Substring(0, maximo)); p = p.Substring(maximo);
                }
                if (atual.Length > 0 && atual.Length + 1 + p.Length > maximo) { linhas.Add(atual.ToString()); atual.Clear(); }
                if (atual.Length > 0) atual.Append(' ');
                atual.Append(p);
            }
            if (atual.Length > 0) linhas.Add(atual.ToString());
            return linhas.Count > 0 ? linhas : new List<string> { texto };
        }

        static void Tamanho(NoDesenho n)
        {
            double lt = n.Linhas.Max(l => l.Length) * LarguraChar, at = n.Linhas.Count * AlturaLinha;
            if (n.Tipo == "inicio" || n.Tipo == "fim") { n.w = Math.Max(96, lt + 36); n.h = Math.Max(38, at + 16); }
            else if (n.Tipo == "regra" || n.Tipo == "divisao" || n.Tipo == "juncao") { n.w = Math.Max(110, lt * 1.35 + 30); n.h = Math.Max(58, at * 1.6 + 26); }
            else { n.w = Math.Max(150, lt + 30); n.h = Math.Max(46, at + 22); }
            if (n.Extras.Count > 0)
            {
                n.w = Math.Max(n.w, n.Extras.Max(l => l.Length) * LarguraExtra + 30);
                n.h += n.Extras.Count * AlturaExtra + 6;
            }
        }

        public const double LarguraExtra = 6.4, AlturaExtra = 14;

        // ------------------------------------------------------------ grafo

        public static HashSet<int> RemoverCiclos(List<string> ids, List<KeyValuePair<string, string>> arestas)
        {
            var saidas = new Dictionary<string, List<KeyValuePair<string, int>>>();
            var entrada = new Dictionary<string, int>();
            foreach (var id in ids) { saidas[id] = new List<KeyValuePair<string, int>>(); entrada[id] = 0; }
            for (int i = 0; i < arestas.Count; i++)
            {
                saidas[arestas[i].Key].Add(new KeyValuePair<string, int>(arestas[i].Value, i));
                entrada[arestas[i].Value]++;
            }
            var estado = new Dictionary<string, int>();
            var voltas = new HashSet<int>();
            var raizes = ids.Where(n => entrada[n] == 0).Concat(ids.Where(n => entrada[n] > 0));
            foreach (var raiz in raizes)
            {
                if (estado.ContainsKey(raiz)) continue;
                var pilha = new Stack<KeyValuePair<string, int>>();   // nó, próximo índice
                pilha.Push(new KeyValuePair<string, int>(raiz, 0));
                estado[raiz] = 1;
                while (pilha.Count > 0)
                {
                    var topo = pilha.Pop();
                    var lista = saidas[topo.Key];
                    if (topo.Value >= lista.Count) { estado[topo.Key] = 2; continue; }
                    pilha.Push(new KeyValuePair<string, int>(topo.Key, topo.Value + 1));
                    var prox = lista[topo.Value];
                    int s;
                    if (estado.TryGetValue(prox.Key, out s)) { if (s == 1) voltas.Add(prox.Value); }
                    else { estado[prox.Key] = 1; pilha.Push(new KeyValuePair<string, int>(prox.Key, 0)); }
                }
            }
            return voltas;
        }

        public static Dictionary<string, int> Camadas(List<string> ids, List<KeyValuePair<string, string>> dag)
        {
            var pred = ids.ToDictionary(n => n, n => new List<string>());
            var succ = ids.ToDictionary(n => n, n => new List<string>());
            var grau = ids.ToDictionary(n => n, n => 0);
            foreach (var a in dag) { succ[a.Key].Add(a.Value); pred[a.Value].Add(a.Key); grau[a.Value]++; }
            var fila = new Queue<string>(ids.Where(n => grau[n] == 0));
            var camada = ids.ToDictionary(n => n, n => 0);
            var topo = new List<string>();
            while (fila.Count > 0)
            {
                var n = fila.Dequeue();
                topo.Add(n);
                foreach (var d in succ[n])
                {
                    camada[d] = Math.Max(camada[d], camada[n] + 1);
                    if (--grau[d] == 0) fila.Enqueue(d);
                }
            }
            for (int i = topo.Count - 1; i >= 0; i--)
            {
                var n = topo[i];
                if (pred[n].Count == 0 && succ[n].Count > 0) camada[n] = Math.Max(camada[n], succ[n].Min(d => camada[d]) - 1);
            }
            return camada;
        }

        public static Dictionary<string, int> OrdemFuncoes(List<string> comps, List<Dep> deps)
        {
            var pares = deps.Where(d => comps.Contains(d.Origem) && comps.Contains(d.Destino) && d.Origem != d.Destino)
                            .Select(d => new KeyValuePair<string, string>(d.Origem, d.Destino)).ToList();
            var voltas = RemoverCiclos(comps, pares);
            var dag = pares.Where((p, i) => !voltas.Contains(i)).ToList();
            var camada = Camadas(comps, dag);
            return comps.ToDictionary(c => c, c => camada[c] + 1);
        }

        // ------------------------------------------------------------ visão comum

        public static Desenho Calcular(Visao visao)
        {
            if (visao.Composta != null) return CalcularComposta(visao);
            if (visao.Id == "geral" && visao.Nos.Values.Any(n => n.Tipo == "modo")) return CalcularQuadro(visao);
            var des = new Desenho { Visao = visao };
            bool lr = visao.Direcao == "LR";
            foreach (var n in visao.Nos.Values)
            {
                var nd = new NoDesenho { Id = n.Id, Rotulo = n.Rotulo, Tipo = n.Tipo, Detalhes = n.Detalhes, Link = n.Link, Linhas = Quebrar(n.Rotulo),
                                         Extras = n.Extras.Select(x => x.Length > 46 ? x.Substring(0, 45) + "…" : x).ToList() };
                Tamanho(nd);
                if (lr) { var t = nd.w; nd.w = nd.h; nd.h = t; }
                des.Nos[n.Id] = nd;
            }
            var ids = des.Nos.Keys.ToList();
            if (ids.Count == 0) return des;

            var validas = visao.Arestas.Where(a => des.Nos.Contains(a.Origem) && des.Nos.Contains(a.Destino)).ToList();
            var pares = validas.Select(a => new KeyValuePair<string, string>(a.Origem, a.Destino)).ToList();
            var loops = new HashSet<int>(Enumerable.Range(0, pares.Count).Where(i => pares[i].Key == pares[i].Value));
            var normaisIdx = Enumerable.Range(0, pares.Count).Where(i => !loops.Contains(i)).ToList();
            var voltasLocal = RemoverCiclos(ids, normaisIdx.Select(i => pares[i]).ToList());
            var voltas = new HashSet<int>(voltasLocal.Select(k => normaisIdx[k]));
            var dag = Enumerable.Range(0, pares.Count).Where(i => !loops.Contains(i) && !voltas.Contains(i)).Select(i => pares[i]).ToList();

            var camada = Camadas(ids, dag);
            var usados = new HashSet<string>(pares.SelectMany(p => new[] { p.Key, p.Value }));
            var isolados = ids.Where(n => !usados.Contains(n)).ToList();

            var dummies = new Dictionary<string, int>();
            var cadeias = new Dictionary<int, List<string>>();
            int contador = 0;
            for (int i = 0; i < pares.Count; i++)
            {
                if (loops.Contains(i) || voltas.Contains(i)) continue;
                var cad = new List<string> { pares[i].Key };
                for (int c = camada[pares[i].Key] + 1; c < camada[pares[i].Value]; c++)
                {
                    string nome = "__d" + (contador++);
                    dummies[nome] = c; cad.Add(nome);
                }
                cad.Add(pares[i].Value);
                cadeias[i] = cad;
            }

            var todas = new SortedDictionary<int, List<string>>();
            Action<int, string> por = (c, n) => { if (!todas.ContainsKey(c)) todas[c] = new List<string>(); todas[c].Add(n); };
            foreach (var n in ids) if (!isolados.Contains(n)) por(camada[n], n);
            foreach (var kv in dummies) por(kv.Value, kv.Key);
            if (isolados.Count > 0)
            {
                int bas = todas.Count > 0 ? todas.Keys.Max() + 1 : 0;
                int porLinha = Math.Max(4, (int)Math.Sqrt(isolados.Count) + 1);
                for (int k = 0; k < isolados.Count; k++) { camada[isolados[k]] = bas + k / porLinha; por(camada[isolados[k]], isolados[k]); }
            }

            var cima = new Dictionary<string, List<string>>();
            var baixo = new Dictionary<string, List<string>>();
            foreach (var l in todas.Values) foreach (var n in l) { cima[n] = new List<string>(); baixo[n] = new List<string>(); }
            foreach (var cad in cadeias.Values)
                for (int k = 0; k + 1 < cad.Count; k++) { baixo[cad[k]].Add(cad[k + 1]); cima[cad[k + 1]].Add(cad[k]); }

            var niveis = todas.Keys.ToList();
            var ordem = new Dictionary<string, double>();
            foreach (var c in niveis) for (int k = 0; k < todas[c].Count; k++) ordem[todas[c][k]] = k;
            for (int it = 0; it < 12; it++)
            {
                var seq = it % 2 == 0 ? niveis.Skip(1).ToList() : niveis.Take(niveis.Count - 1).Reverse().ToList();
                var viz = it % 2 == 0 ? cima : baixo;
                foreach (var c in seq)
                {
                    var bari = todas[c].ToDictionary(n => n, n => viz[n].Count > 0 ? viz[n].Average(x => ordem[x]) : ordem[n]);
                    todas[c] = todas[c].OrderBy(n => bari[n]).ThenBy(n => ordem[n]).ToList();
                    for (int k = 0; k < todas[c].Count; k++) ordem[todas[c][k]] = k;
                }
            }

            Func<string, double> larg = n => des.Nos.Contains(n) ? des.Nos[n].w : 8;
            Func<string, double> alt = n => des.Nos.Contains(n) ? des.Nos[n].h : 0;
            var cx = new Dictionary<string, double>();
            foreach (var c in niveis)
            {
                double x = 0;
                foreach (var n in todas[c]) { cx[n] = x + larg(n) / 2; x += larg(n) + GapNo; }
            }
            for (int it = 0; it < 8; it++)
            {
                var seq = it % 2 == 0 ? niveis : Enumerable.Reverse(niveis).ToList();
                foreach (var c in seq)
                {
                    var lista = todas[c];
                    int k = lista.Count;
                    var xs = lista.Select(n => { var v = cima[n].Concat(baixo[n]).ToList(); return v.Count > 0 ? v.Average(q => cx[q]) : cx[n]; }).ToArray();
                    var sep = new double[Math.Max(0, k - 1)];
                    for (int i = 0; i + 1 < k; i++) sep[i] = (larg(lista[i]) + larg(lista[i + 1])) / 2 + GapNo;
                    var ida = (double[])xs.Clone();
                    for (int i = 1; i < k; i++) ida[i] = Math.Max(ida[i], ida[i - 1] + sep[i - 1]);
                    var volta = (double[])xs.Clone();
                    for (int i = k - 2; i >= 0; i--) volta[i] = Math.Min(volta[i], volta[i + 1] - sep[i]);
                    var fin = new double[k];
                    for (int i = 0; i < k; i++) fin[i] = (ida[i] + volta[i]) / 2;
                    for (int i = 1; i < k; i++) fin[i] = Math.Max(fin[i], fin[i - 1] + sep[i - 1]);
                    for (int i = 0; i < k; i++) cx[lista[i]] = fin[i];
                }
            }
            double minx = cx.Min(kv => kv.Value - larg(kv.Key) / 2);
            foreach (var k in cx.Keys.ToList()) cx[k] -= minx - Margem;

            var cy = new Dictionary<string, double>();
            double yy = Margem;
            foreach (var c in niveis)
            {
                double h = Math.Max(10, todas[c].Max(n => alt(n)));
                foreach (var n in todas[c]) cy[n] = yy + h / 2;
                bool temRotulo = Enumerable.Range(0, pares.Count).Any(i => !loops.Contains(i) && validas[i].Rotulo.Length > 0 && todas[c].Contains(pares[i].Key));
                yy += h + (lr ? GapCamada + 50 : GapCamada) + (temRotulo ? 14 : 0);
            }
            foreach (var kv in des.Nos.Itens) { kv.Value.x = cx[kv.Key] - kv.Value.w / 2; kv.Value.y = cy[kv.Key] - kv.Value.h / 2; }

            var saidas = new Dictionary<string, List<KeyValuePair<int, string>>>();
            var entradas = new Dictionary<string, List<KeyValuePair<int, string>>>();
            foreach (var kv in cadeias)
            {
                var cad = kv.Value;
                if (!saidas.ContainsKey(cad[0])) saidas[cad[0]] = new List<KeyValuePair<int, string>>();
                if (!entradas.ContainsKey(cad[cad.Count - 1])) entradas[cad[cad.Count - 1]] = new List<KeyValuePair<int, string>>();
                saidas[cad[0]].Add(new KeyValuePair<int, string>(kv.Key, cad[1]));
                entradas[cad[cad.Count - 1]].Add(new KeyValuePair<int, string>(kv.Key, cad[cad.Count - 2]));
            }
            Func<string, List<KeyValuePair<int, string>>, int, bool, P> porta = (n, lista, alvo, emBaixo) =>
            {
                var nd = des.Nos[n];
                var ord = lista.OrderBy(t => cx[t.Value]).ToList();
                int k = ord.Count;
                double passo = Math.Min(22, nd.w / (k + 1));
                for (int j = 0; j < k; j++)
                    if (ord[j].Key == alvo) return new P(nd.Cx + (j - (k - 1) / 2.0) * passo, emBaixo ? nd.y + nd.h : nd.y);
                return new P(nd.Cx, emBaixo ? nd.y + nd.h : nd.y);
            };

            double direitaMax = des.Nos.Values.Max(n => n.x + n.w);
            int nVolta = 0;
            for (int i = 0; i < validas.Count; i++)
            {
                var a = validas[i];
                var ad = new ArestaDesenho { Origem = a.Origem, Destino = a.Destino, Rotulo = a.Rotulo, Estilo = a.Estilo };
                var no = des.Nos[a.Origem]; var nd = des.Nos[a.Destino];
                if (loops.Contains(i))
                {
                    double x0 = no.x + no.w, y0 = no.Cy - 8;
                    ad.Pontos = new List<P> { new P(x0, y0), new P(x0 + 26, y0), new P(x0 + 26, y0 + 16), new P(x0, y0 + 16) };
                    ad.Volta = true; ad.PosRotulo = new P(x0 + 30, y0 + 8);
                }
                else if (voltas.Contains(i))
                {
                    nVolta++;
                    double topo = Math.Min(no.y, nd.y), bas = Math.Max(no.y + no.h, nd.y + nd.h);
                    double limite = des.Nos.Values.Where(q => q.y + q.h >= topo && q.y <= bas).Select(q => q.x + q.w)
                                       .Concat(new[] { no.x + no.w, nd.x + nd.w }).Max();
                    double xr = limite + 24 + 14 * (nVolta - 1);
                    double off = 6 * ((nVolta - 1) % 3);
                    double sx = no.x + no.w * 0.78, tx = nd.x + nd.w * 0.78;
                    double yb = no.y + no.h + 12 + off, yt = nd.y - 12 - off;
                    ad.Pontos = new List<P> { new P(sx, no.y + no.h), new P(sx, yb), new P(xr, yb), new P(xr, yt), new P(tx, yt), new P(tx, nd.y) };
                    ad.Volta = true; ad.PosRotulo = new P(xr + 4, (yb + yt) / 2);
                    direitaMax = Math.Max(direitaMax, xr + 10);
                }
                else
                {
                    var cad = cadeias[i];
                    var pts = new List<P> { porta(a.Origem, saidas[a.Origem], i, true) };
                    for (int k = 1; k + 1 < cad.Count; k++) pts.Add(new P(cx[cad[k]], cy[cad[k]]));
                    pts.Add(porta(a.Destino, entradas[a.Destino], i, false));
                    ad.Pontos = pts;
                    if (lr) ad.PosRotulo = PontoAoLongo(pts, Comprimento(pts) * 0.5);
                    else if (saidas[a.Origem].Count > 1) ad.PosRotulo = PontoAoLongo(pts, Math.Max(24, Comprimento(pts) * 0.42));
                    else ad.PosRotulo = PontoAoLongo(pts, 24);
                }
                des.Arestas.Add(ad);
            }

            double largura = Math.Max(direitaMax, des.Nos.Values.Max(n => n.x + n.w)) + Margem + 60;
            double altura = des.Nos.Values.Max(n => n.y + n.h) + Margem;
            if (lr)
            {
                foreach (var n in des.Nos.Values) { double t = n.x; n.x = n.y; n.y = t; t = n.w; n.w = n.h; n.h = t; }
                foreach (var a in des.Arestas)
                {
                    a.Pontos = a.Pontos.Select(p => new P(p.Y, p.X)).ToList();
                    if (a.PosRotulo.HasValue) a.PosRotulo = new P(a.PosRotulo.Value.Y, a.PosRotulo.Value.X);
                }
                double t2 = largura; largura = altura + 40; altura = t2;
            }
            des.Largura = largura; des.Altura = altura;
            return des;
        }

        public static double Comprimento(List<P> pts)
        {
            double s = 0;
            for (int i = 0; i + 1 < pts.Count; i++) s += Math.Sqrt(Math.Pow(pts[i + 1].X - pts[i].X, 2) + Math.Pow(pts[i + 1].Y - pts[i].Y, 2));
            return s;
        }

        public static P PontoAoLongo(List<P> pts, double dist)
        {
            if (pts.Count < 2) return pts[0];
            dist = Math.Min(dist, Comprimento(pts) * 0.45);
            for (int i = 0; i + 1 < pts.Count; i++)
            {
                var a = pts[i]; var b = pts[i + 1];
                double seg = Math.Sqrt(Math.Pow(b.X - a.X, 2) + Math.Pow(b.Y - a.Y, 2));
                if (seg >= dist && seg > 0) { double t = dist / seg; return new P(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t); }
                dist -= seg;
            }
            return pts[pts.Count - 1];
        }

        // ------------------------------------------------------------ visão de pattern

        public const double Cabecalho = 52;
        const double Pad = 14, GapColuna = 110, GapGrupo = 36;

        /// Visão geral em quadro: um cartão por fulfillment mode com os patterns dentro (colunas tipo "masonry").
        static Desenho CalcularQuadro(Visao visao)
        {
            var des = new Desenho { Visao = visao };
            var grupos = new List<GrupoDesenho>();
            var itensDe = new Dictionary<string, List<NoDesenho>>();
            foreach (var modo in visao.Nos.Values.Where(n => n.Tipo == "modo"))
            {
                var itens = new List<NoDesenho>();
                foreach (var a in visao.Arestas.Where(a => a.Origem == modo.Id))
                {
                    var p = visao.Nos.Get(a.Destino);
                    if (p == null) continue;
                    string qtd = p.Detalhes.Get("functions");
                    string texto = p.Rotulo + (qtd != null ? "   (" + qtd + " function(s))" : "");
                    itens.Add(new NoDesenho { Id = p.Id, Rotulo = p.Rotulo, Tipo = "padrao_item", Detalhes = p.Detalhes, Link = p.Link, Linhas = QuebrarPalavras(texto, 44) });
                }
                var g = new GrupoDesenho { Id = modo.Id, Rotulo = modo.Rotulo, Subtitulo = itens.Count + " pattern(s)", Tipo = "modo", SemSelo = true, Detalhes = modo.Detalhes };
                grupos.Add(g); itensDe[g.Id] = itens;
                des.Grupos[g.Id] = g;
            }
            double larg = Math.Max(280, grupos.SelectMany(g => itensDe[g.Id]).Select(n => n.Linhas.Max(l => l.Length) * LarguraChar + 28 + 2 * Pad)
                                                .Concat(grupos.Select(g => g.Rotulo.Length * 9.0 + 40)).DefaultIfEmpty(280).Max());
            int ncols = Math.Max(1, Math.Min(grupos.Count, (int)Math.Round(Math.Sqrt(grupos.Count * 1.3))));
            var alturas = new double[ncols];
            for (int i = 0; i < ncols; i++) alturas[i] = Margem;
            foreach (var g in grupos)
            {
                double y = Cabecalho + Pad;
                foreach (var n in itensDe[g.Id]) { n.h = n.Linhas.Count * AlturaLinha + 14; n.w = larg - 2 * Pad; n.y = y; y += n.h + 8; }
                g.w = larg; g.h = itensDe[g.Id].Count > 0 ? y - 8 + Pad : Cabecalho + 2;
                int c = Array.IndexOf(alturas, alturas.Min());
                g.x = Margem + c * (larg + 36); g.y = alturas[c];
                alturas[c] += g.h + 28;
                foreach (var n in itensDe[g.Id]) { n.x = g.x + Pad; n.y += g.y; des.Nos[n.Id] = n; }
            }
            des.Largura = Margem + ncols * (larg + 36) - 36 + Margem;
            des.Altura = alturas.Max() - 28 + Margem;
            return des;
        }

        static Desenho CalcularComposta(Visao visao)
        {
            var des = new Desenho { Visao = visao };
            var comp = visao.Composta;
            var colunas = new SortedDictionary<int, List<string>>();
            var internos = new Dictionary<string, List<KeyValuePair<NoDesenho, P>>>();
            foreach (var f in comp.Funcoes)
            {
                string gid = "fn:" + f.Chave;
                string sub = f.Externo ? f.Produto
                           : f.Processo == null ? "process não encontrado no .par"
                           : f.Inferido ? "process ligado pelo nome, conferir"
                           : f.Fluxos.Count > 1 ? f.Fluxos.Count + " fluxo(s)" : "";
                var g = new GrupoDesenho { Id = gid, Rotulo = f.Nome, Subtitulo = sub, Passo = f.Passo, Coluna = f.Coluna, Externo = f.Externo,
                                           Tipo = f.Tipo, Detalhes = f.Detalhes, Link = f.Externo ? null : f.Link };
                var itens = new List<NoDesenho>();
                for (int j = 0; j < f.ExtItens.Count; j++)
                {
                    var dx = new Detalhes(); dx.Set("de outro pattern", f.ExtItens[j]);
                    itens.Add(new NoDesenho { Id = gid + "::x" + j, Rotulo = f.ExtItens[j], Tipo = "externo_item", Detalhes = dx, Linhas = QuebrarPalavras(f.ExtItens[j], 54) });
                }
                for (int j = 0; j < f.Fluxos.Count; j++)
                {
                    var fl = f.Fluxos[j];
                    string texto = fl.Descricao != null ? fl.Nome + " - " + fl.Descricao : fl.Nome;
                    if (fl.Nivel > 0) texto = "↳ " + texto;
                    var det = new Detalhes();
                    det.Set("process", fl.Nome);
                    det.Set("descrição", fl.Descricao ?? "(sem descrição no .par)");
                    itens.Add(new NoDesenho
                    {
                        Id = gid + "::" + j + ":" + fl.Nome, Rotulo = texto, Tipo = "fluxo", Detalhes = det,
                        Link = "processo:" + fl.Nome, Nivel = fl.Nivel, Linhas = QuebrarPalavras(texto, 54)
                    });
                }
                double largItens = itens.Count > 0 ? itens.Max(n => n.Linhas.Max(l => l.Length) * LarguraChar + 28 + 18 * n.Nivel) : 0;
                g.w = new[] { f.Externo ? 220 : 280, f.Nome.Length * 8.5 + 70, sub.Length * 6.6 + 60, largItens + 2 * Pad }.Max();
                double y = Cabecalho + Pad;
                var rel = new List<KeyValuePair<NoDesenho, P>>();
                foreach (var n in itens)
                {
                    n.h = n.Linhas.Count * AlturaLinha + 14;
                    n.w = g.w - 2 * Pad - 18 * n.Nivel;
                    rel.Add(new KeyValuePair<NoDesenho, P>(n, new P(Pad + 18 * n.Nivel, y)));
                    y += n.h + 8;
                }
                g.h = itens.Count > 0 ? y - 8 + Pad : Cabecalho + 2;
                internos[gid] = rel;
                des.Grupos[gid] = g;
                if (!colunas.ContainsKey(f.Coluna)) colunas[f.Coluna] = new List<string>();
                colunas[f.Coluna].Add(gid);
            }

            double x = Margem, altura = 0;
            var col = new Dictionary<int, double[]>();
            foreach (var kv in colunas)
            {
                double lc = kv.Value.Max(g => des.Grupos[g].w);
                col[kv.Key] = new[] { x, x + lc };
                double y = Margem;
                foreach (var gid in kv.Value)
                {
                    var g = des.Grupos[gid];
                    g.x = x + (lc - g.w) / 2; g.y = y;
                    y += g.h + GapGrupo;
                    foreach (var r in internos[gid]) { r.Key.x = g.x + r.Value.X; r.Key.y = g.y + r.Value.Y; des.Nos[r.Key.Id] = r.Key; }
                }
                altura = Math.Max(altura, y - GapGrupo);
                x += lc + GapColuna;
            }

            int nCima = 0;
            foreach (var d in comp.Deps)
            {
                var go = des.Grupos.Get("fn:" + d.Origem); var gd = des.Grupos.Get("fn:" + d.Destino);
                if (go == null || gd == null || go == gd) continue;
                var ad = new ArestaDesenho { Origem = go.Id, Destino = gd.Id, Rotulo = d.Tipo ?? "", Lr = true };
                double y0 = go.y + Cabecalho / 2, y1 = gd.y + Cabecalho / 2;
                if (gd.Coluna == go.Coluna + 1)
                {
                    ad.Pontos = new List<P> { new P(go.x + go.w, y0), new P(gd.x, y1) };
                    ad.PosRotulo = new P((go.x + go.w + gd.x) / 2, (y0 + y1) / 2);
                }
                else
                {
                    nCima++;
                    double faixa = Margem - 18 * nCima, desvio = 8 * ((nCima - 1) % 5);
                    double xs = col[go.Coluna][1] + 22 + desvio, xt = col[gd.Coluna][0] - 22 - desvio;
                    ad.Pontos = new List<P> { new P(go.x + go.w, y0), new P(xs, y0), new P(xs, faixa), new P(xt, faixa), new P(xt, y1), new P(gd.x, y1) };
                    ad.Volta = gd.Coluna <= go.Coluna;
                    ad.PosRotulo = new P((xs + xt) / 2, faixa);
                    ad.Estilo = "reta";
                }
                des.Arestas.Add(ad);
            }
            double desloc = nCima > 0 ? 18 * nCima + 14 : 0;
            if (desloc > 0)
            {
                foreach (var g in des.Grupos.Values) g.y += desloc;
                foreach (var n in des.Nos.Values) n.y += desloc;
                foreach (var a in des.Arestas)
                {
                    a.Pontos = a.Pontos.Select(p => new P(p.X, p.Y + desloc)).ToList();
                    if (a.PosRotulo.HasValue) a.PosRotulo = new P(a.PosRotulo.Value.X, a.PosRotulo.Value.Y + desloc);
                }
            }
            des.Largura = x - GapColuna + Margem;
            des.Altura = altura + desloc + Margem;
            return des;
        }
    }
}
