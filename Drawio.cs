// Desenhos -> .drawio com uma página por fluxo e links entre as páginas.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace OsmFluxos
{
    public static class Drawio
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static string I(double v) { return Math.Round(v).ToString(Inv); }
        static string F3(double v) { return v.ToString("0.000", Inv); }

        /// Atributo XML com aspas, quebras de linha preservadas.
        static string A(string s)
        {
            return "\"" + (s ?? "").Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;")
                                   .Replace("\n", "&#10;").Replace("\r", "") + "\"";
        }

        static string H(string s) { return (s ?? "").Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;"); }

        static string EstiloNo(string tipo)
        {
            var e = Estilos.De(tipo);
            string bas = "whiteSpace=wrap;html=1;fillColor=" + e.Fundo + ";strokeColor=" + e.Borda + ";fontColor=" + e.Texto +
                         ";fontSize=12;fontFamily=Segoe UI;strokeWidth=1.6;";
            if (Estilos.Esquerda(tipo)) return "rounded=1;arcSize=12;align=left;spacingLeft=10;" + bas;
            switch (e.Forma)
            {
                case "pilula": return "rounded=1;arcSize=50;fontStyle=1;" + bas;
                case "losango": return "rhombus;" + bas;
                case "duplo": return "shape=process;size=0.04;backgroundOutline=1;" + bas;
                case "arredondado": return "rounded=1;arcSize=18;" + bas;
                default: return "rounded=1;arcSize=6;" + (Estilos.Negrito(tipo) ? "fontStyle=1;" : "") + bas;
            }
        }

        static string Dica(Detalhes d)
        {
            if (d == null) return "";
            var l = d.Where(kv => kv.Key != "arquivo").Select(kv => kv.Key + ": " + kv.Value).Take(24).ToList();
            var arq = d.Get("arquivo");
            if (arq != null) l.Add("arquivo: " + arq);
            return string.Join("\n", l);
        }

        public static void Gerar(List<Desenho> desenhos, string caminho)
        {
            var pagina = new Dictionary<string, string>();
            for (int k = 0; k < desenhos.Count; k++) pagina[desenhos[k].Visao.Id] = "pg" + (k + 1);
            double topo = Estilos.Topo;
            var o = new StringBuilder("<mxfile host=\"Flowchart\" type=\"device\">\n");
            foreach (var d in desenhos)
            {
                var v = d.Visao;
                bool lr = v.Direcao == "LR";
                string pid = pagina[v.Id];
                string nomePagina = v.Modo != null ? v.Modo + " - " + v.Titulo : v.Titulo;
                if (nomePagina.Length > 60) nomePagina = nomePagina.Substring(0, 60);
                o.Append("<diagram id=\"" + pid + "\" name=" + A(nomePagina) + ">");
                o.Append("<mxGraphModel dx=\"1200\" dy=\"800\" grid=\"1\" gridSize=\"10\" guides=\"1\" tooltips=\"1\" connect=\"1\" arrows=\"1\" fold=\"1\" page=\"0\" pageScale=\"1\" math=\"0\" shadow=\"0\"><root><mxCell id=\"0\"/><mxCell id=\"1\" parent=\"0\"/>\n");
                o.Append("<mxCell id=\"" + pid + "-titulo\" value=" + A(v.Titulo) + " style=\"text;html=1;fontSize=18;fontStyle=1;align=left;verticalAlign=top;fontFamily=Segoe UI;\" vertex=\"1\" parent=\"1\"><mxGeometry x=\"20\" y=\"10\" width=\"" + I(Math.Max(300, v.Titulo.Length * 11)) + "\" height=\"28\" as=\"geometry\"/></mxCell>\n");
                if (!string.IsNullOrEmpty(v.Descricao))
                    o.Append("<mxCell id=\"" + pid + "-desc\" value=" + A(v.Descricao) + " style=\"text;html=1;fontSize=12;fontColor=#5b6470;align=left;verticalAlign=top;fontFamily=Segoe UI;\" vertex=\"1\" parent=\"1\"><mxGeometry x=\"20\" y=\"34\" width=\"" + I(Math.Max(300, v.Descricao.Length * 7)) + "\" height=\"20\" as=\"geometry\"/></mxCell>\n");

                var ids = new Dictionary<string, string>();
                int k = 0;
                foreach (var g in d.Grupos.Values)
                {
                    string cid = pid + "-g" + (k++);
                    ids[g.Id] = cid;
                    string rotulo = "<b>" + (g.SemSelo ? "" : g.Externo ? "↗ " : g.Passo + ". ") + H(g.Rotulo) + "</b>" + (g.Subtitulo.Length > 0 ? "<br><font style=\"font-size:11px\" color=\"#5b6470\">" + H(g.Subtitulo) + "</font>" : "");
                    string s = "rounded=1;arcSize=3;whiteSpace=wrap;html=1;verticalAlign=top;align=left;spacingLeft=12;spacingTop=6;fillColor=" + (g.Externo ? Estilos.ExtFundo : Estilos.GrupoFundo) +
                               ";strokeColor=" + (g.Externo ? Estilos.ExtBorda : Estilos.GrupoBorda) + ";strokeWidth=1.6;fontSize=13;fontFamily=Segoe UI;" + (g.Externo ? "dashed=1;" : "");
                    string attrs = "label=" + A(rotulo) + " id=\"" + cid + "\" tipo=\"Function\" tooltip=" + A(Dica(g.Detalhes));
                    if (g.Link != null && pagina.ContainsKey(g.Link)) attrs += " link=" + A("data:page/id," + pagina[g.Link]);
                    o.Append("<UserObject " + attrs + "><mxCell style=" + A(s) + " vertex=\"1\" parent=\"1\"><mxGeometry x=\"" + I(g.x) + "\" y=\"" + I(g.y + topo) +
                             "\" width=\"" + I(g.w) + "\" height=\"" + I(g.h) + "\" as=\"geometry\"/></mxCell></UserObject>\n");
                }
                k = 0;
                foreach (var n in d.Nos.Values)
                {
                    string cid = pid + "-n" + (k++);
                    ids[n.Id] = cid;
                    string geo = "<mxGeometry x=\"" + I(n.x) + "\" y=\"" + I(n.y + topo) + "\" width=\"" + I(n.w) + "\" height=\"" + I(n.h) + "\" as=\"geometry\"/>";
                    string s = EstiloNo(n.Tipo);
                    string dica = Dica(n.Detalhes);
                    string valor = n.Extras.Count == 0 ? n.Rotulo
                        : H(n.Rotulo) + "<br><font style=\"font-size:10px\" color=\"#5b6470\">" + string.Join("<br>", n.Extras.Select(H)) + "</font>";
                    string link = n.Link != null && pagina.ContainsKey(n.Link) ? pagina[n.Link] : null;
                    if (link != null || dica.Length > 0)
                    {
                        string attrs = "label=" + A(valor) + " id=\"" + cid + "\" tipo=" + A(Estilos.De(n.Tipo).Nome);
                        if (dica.Length > 0) attrs += " tooltip=" + A(dica);
                        if (link != null) { attrs += " link=" + A("data:page/id," + link); s += "shadow=1;"; }
                        o.Append("<UserObject " + attrs + "><mxCell style=" + A(s) + " vertex=\"1\" parent=\"1\">" + geo + "</mxCell></UserObject>\n");
                    }
                    else o.Append("<mxCell id=\"" + cid + "\" value=" + A(valor) + " style=" + A(s) + " vertex=\"1\" parent=\"1\">" + geo + "</mxCell>\n");
                }
                k = 0;
                foreach (var a in d.Arestas)
                {
                    string cor = a.Volta ? Estilos.SetaVolta : Estilos.Seta;
                    string s = "edgeStyle=orthogonalEdgeStyle;rounded=1;html=1;endArrow=block;endFill=1;strokeColor=" + cor +
                               ";strokeWidth=1.5;fontSize=11;fontColor=" + cor + ";labelBackgroundColor=#ffffff;fontFamily=Segoe UI;";
                    if (a.Volta || a.Estilo == "inferida") s += "dashed=1;";
                    bool lra = a.Lr ?? lr;
                    var co = d.Caixa(a.Origem); var cd = d.Caixa(a.Destino);
                    List<P> meio = new List<P>();
                    if (a.Origem == a.Destino) { }
                    else if (a.Estilo == "reta" || d.Grupos.Contains(a.Origem))
                    {
                        P p0 = a.Pontos[0], p1 = a.Pontos[a.Pontos.Count - 1];
                        s += "exitX=" + F3((p0.X - co.X) / co.W) + ";exitY=" + F3((p0.Y - co.Y) / co.H) + ";entryX=" + F3((p1.X - cd.X) / cd.W) + ";entryY=" + F3((p1.Y - cd.Y) / cd.H) + ";";
                        meio = a.Pontos.Skip(1).Take(a.Pontos.Count - 2).ToList();
                    }
                    else if (a.Volta)
                    {
                        s += !lra ? "exitX=0.78;exitY=1;entryX=0.78;entryY=0;" : "exitX=1;exitY=0.78;entryX=0;entryY=0.78;";
                        meio = a.Pontos.Skip(1).Take(a.Pontos.Count - 2).ToList();
                    }
                    else
                    {
                        P p0 = a.Pontos[0], p1 = a.Pontos[a.Pontos.Count - 1];
                        if (lra) s += "exitX=1;exitY=" + F3((p0.Y - co.Y) / co.H) + ";entryX=0;entryY=" + F3((p1.Y - cd.Y) / cd.H) + ";";
                        else s += "exitX=" + F3((p0.X - co.X) / co.W) + ";exitY=1;entryX=" + F3((p1.X - cd.X) / cd.W) + ";entryY=0;";
                        meio = a.Pontos.Skip(1).Take(a.Pontos.Count - 2).ToList();
                    }
                    string pontos = meio.Count > 0 ? "<Array as=\"points\">" + string.Concat(meio.Select(p => "<mxPoint x=\"" + I(p.X) + "\" y=\"" + I(p.Y + topo) + "\"/>")) + "</Array>" : "";
                    o.Append("<mxCell id=\"" + pid + "-e" + (k++) + "\" value=" + A(a.Rotulo) + " style=" + A(s) + " edge=\"1\" parent=\"1\" source=\"" + ids[a.Origem] +
                             "\" target=\"" + ids[a.Destino] + "\"><mxGeometry relative=\"1\" as=\"geometry\">" + pontos + "</mxGeometry></mxCell>\n");
                }
                if (!string.IsNullOrEmpty(d.Rodape))
                    o.Append("<mxCell id=\"" + pid + "-rodape\" value=" + A("Cartridge: " + d.Rodape) + " style=\"text;html=1;fontSize=11;fontColor=#7500C0;align=left;verticalAlign=top;fontFamily=Segoe UI;\" vertex=\"1\" parent=\"1\"><mxGeometry x=\"20\" y=\"" +
                             I(d.Altura + topo + 16) + "\" width=\"" + I(Math.Max(400, d.Rodape.Length * 7 + 80)) + "\" height=\"20\" as=\"geometry\"/></mxCell>\n");
                o.Append("</root></mxGraphModel></diagram>\n");
            }
            o.Append("</mxfile>");
            File.WriteAllText(caminho, o.ToString(), new UTF8Encoding(false));
        }
    }
}
