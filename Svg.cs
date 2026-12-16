// Desenho -> SVG (arquivo solto e também embutido na página HTML).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security;
using System.Text;

namespace OsmFluxos
{
    public static class Svg
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        public static string F(double v) { return v.ToString("0.0", Inv); }
        public static string Esc(string s) { return SecurityElement.Escape(s ?? ""); }

        public static string CaminhoCurvo(List<P> pts, bool lr)
        {
            if (pts.Count < 2) return "";
            var sb = new StringBuilder("M" + F(pts[0].X) + "," + F(pts[0].Y));
            for (int i = 0; i + 1 < pts.Count; i++)
            {
                var a = pts[i]; var b = pts[i + 1];
                if (lr)
                {
                    double m = (b.X - a.X) / 2;
                    sb.Append(" C" + F(a.X + m) + "," + F(a.Y) + " " + F(b.X - m) + "," + F(b.Y) + " " + F(b.X) + "," + F(b.Y));
                }
                else
                {
                    double m = (b.Y - a.Y) / 2;
                    sb.Append(" C" + F(a.X) + "," + F(a.Y + m) + " " + F(b.X) + "," + F(b.Y - m) + " " + F(b.X) + "," + F(b.Y));
                }
            }
            return sb.ToString();
        }

        public static string CaminhoReto(List<P> pts)
        {
            return "M" + string.Join(" L", pts.Select(p => F(p.X) + "," + F(p.Y)));
        }

        static string Forma(NoDesenho n, Estilo e)
        {
            string attrs = "fill=\"" + e.Fundo + "\" stroke=\"" + e.Borda + "\" stroke-width=\"1.6\"";
            double x = n.x, y = n.y, w = n.w, h = n.h;
            switch (e.Forma)
            {
                case "pilula":
                    return "<rect x=\"" + F(x) + "\" y=\"" + F(y) + "\" width=\"" + F(w) + "\" height=\"" + F(h) + "\" rx=\"" + F(h / 2) + "\" " + attrs + "/>";
                case "losango":
                    return "<polygon points=\"" + F(x + w / 2) + "," + F(y) + " " + F(x + w) + "," + F(y + h / 2) + " " + F(x + w / 2) + "," + F(y + h) + " " + F(x) + "," + F(y + h / 2) + "\" " + attrs + "/>";
                case "duplo":
                    return "<rect x=\"" + F(x) + "\" y=\"" + F(y) + "\" width=\"" + F(w) + "\" height=\"" + F(h) + "\" rx=\"3\" " + attrs + "/>" +
                           "<line x1=\"" + F(x + 8) + "\" y1=\"" + F(y) + "\" x2=\"" + F(x + 8) + "\" y2=\"" + F(y + h) + "\" stroke=\"" + e.Borda + "\" stroke-width=\"1.2\"/>" +
                           "<line x1=\"" + F(x + w - 8) + "\" y1=\"" + F(y) + "\" x2=\"" + F(x + w - 8) + "\" y2=\"" + F(y + h) + "\" stroke=\"" + e.Borda + "\" stroke-width=\"1.2\"/>";
                default:
                    return "<rect x=\"" + F(x) + "\" y=\"" + F(y) + "\" width=\"" + F(w) + "\" height=\"" + F(h) + "\" rx=\"" + (e.Forma == "arredondado" ? "10" : "3") + "\" " + attrs + "/>";
            }
        }

        static string Selo(double x, double y, string cor, double t = 12)
        {
            return "<g transform=\"translate(" + F(x) + "," + F(y) + ")\"><rect width=\"" + F(t) + "\" height=\"" + F(t) + "\" rx=\"2\" fill=\"" + cor + "\"/>" +
                   "<path d=\"M3.5," + F(t - 3.5) + " L" + F(t - 3.5) + ",3.5 M5,3.5 L" + F(t - 3.5) + ",3.5 L" + F(t - 3.5) + "," + F(t - 5) + "\" stroke=\"#fff\" stroke-width=\"1.4\" fill=\"none\"/></g>";
        }

        public static string Gerar(Desenho des, bool interativo = false)
        {
            var v = des.Visao;
            bool lr = v.Direcao == "LR";
            var tipos = Estilos.TiposUsados(des);
            double largura = Estilos.LarguraTotal(des), altura = Estilos.AlturaTotal(des);
            var p = new StringBuilder();
            p.Append("<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 " + largura.ToString("0", Inv) + " " + altura.ToString("0", Inv) +
                     "\" width=\"" + largura.ToString("0", Inv) + "\" height=\"" + altura.ToString("0", Inv) + "\" font-family=\"" + Esc(Estilos.Fonte) + "\">\n");
            p.Append("<defs>");
            foreach (var m in new[] { new[] { "seta", Estilos.Seta }, new[] { "seta-volta", Estilos.SetaVolta } })
                p.Append("<marker id=\"" + m[0] + "\" viewBox=\"0 0 10 10\" refX=\"9\" refY=\"5\" markerUnits=\"userSpaceOnUse\" markerWidth=\"11\" markerHeight=\"11\" orient=\"auto-start-reverse\">" +
                         "<path d=\"M0,0 L10,5 L0,10 z\" fill=\"" + m[1] + "\"/></marker>");
            p.Append("</defs>\n<rect width=\"100%\" height=\"100%\" fill=\"#ffffff\"/>\n");
            p.Append("<text x=\"24\" y=\"30\" font-size=\"18\" font-weight=\"600\" fill=\"" + Estilos.Texto + "\">" + Esc(v.Titulo) + "</text>\n");
            if (!string.IsNullOrEmpty(v.Descricao))
                p.Append("<text x=\"24\" y=\"48\" font-size=\"12\" fill=\"" + Estilos.TextoSuave + "\">" + Esc(v.Descricao) + "</text>\n");
            p.Append("<g transform=\"translate(0," + F(Estilos.Topo) + ")\">\n");

            if (des.Grupos.Count > 0)
            {
                p.Append("<g class=\"fns\">\n");
                foreach (var g in des.Grupos.Values)
                {
                    string extra = g.Link != null ? " data-link=\"" + Esc(g.Link) + "\"" : "";
                    string dica = g.SemSelo ? g.Rotulo + " - " + g.Subtitulo : (g.Externo ? "Function de outro pattern: " : g.Passo + ". ") + g.Rotulo + (g.Subtitulo.Length > 0 ? " - " + g.Subtitulo : "");
                    double x = g.x, y = g.y, w = g.w, c = Layout.Cabecalho;
                    p.Append("<g class=\"no fn\" data-id=\"" + Esc(g.Id) + "\"" + extra + "><title>" + Esc(dica) + "</title>");
                    string gf = g.Externo ? Estilos.ExtFundo : Estilos.GrupoFundo, gb = g.Externo ? Estilos.ExtBorda : Estilos.GrupoBorda, gc = g.Externo ? Estilos.ExtCabecalho : Estilos.GrupoCabecalho;
                    p.Append("<rect x=\"" + F(x) + "\" y=\"" + F(y) + "\" width=\"" + F(w) + "\" height=\"" + F(g.h) + "\" rx=\"10\" fill=\"" + gf + "\" stroke=\"" + gb + "\" stroke-width=\"1.6\"" + (g.Externo ? " stroke-dasharray=\"6 4\"" : "") + "/>");
                    p.Append("<path d=\"M" + F(x) + "," + F(y + c) + " L" + F(x) + "," + F(y + 10) + " Q" + F(x) + "," + F(y) + " " + F(x + 10) + "," + F(y) +
                             " L" + F(x + w - 10) + "," + F(y) + " Q" + F(x + w) + "," + F(y) + " " + F(x + w) + "," + F(y + 10) + " L" + F(x + w) + "," + F(y + c) + " Z\" fill=\"" + gc + "\" stroke=\"none\"/>");
                    if (g.h > c + 4)
                        p.Append("<line x1=\"" + F(x) + "\" y1=\"" + F(y + c) + "\" x2=\"" + F(x + w) + "\" y2=\"" + F(y + c) + "\" stroke=\"" + Estilos.GrupoBorda + "\" stroke-opacity=\"0.35\"/>");
                    if (!g.SemSelo) p.Append("<circle cx=\"" + F(x + 22) + "\" cy=\"" + F(y + 26) + "\" r=\"12\" fill=\"" + (g.Externo ? Estilos.ExtBorda : Estilos.GrupoSelo) + "\"/>");
                    if (!g.SemSelo) p.Append("<text x=\"" + F(x + 22) + "\" y=\"" + F(y + 30.5) + "\" font-size=\"12\" font-weight=\"700\" text-anchor=\"middle\" fill=\"#fff\">" + (g.Externo ? "↗" : g.Passo.ToString()) + "</text>");
                    double tx = g.SemSelo ? 16 : 42;
                    p.Append("<text x=\"" + F(x + tx) + "\" y=\"" + F(y + (g.Subtitulo.Length > 0 ? 23 : 31)) + "\" font-size=\"13.5\" font-weight=\"600\" fill=\"" + Estilos.Texto + "\">" + Esc(g.Rotulo) + "</text>");
                    if (g.Subtitulo.Length > 0)
                        p.Append("<text x=\"" + F(x + tx) + "\" y=\"" + F(y + 40) + "\" font-size=\"11.5\" fill=\"" + Estilos.TextoSuave + "\">" + Esc(g.Subtitulo) + "</text>");
                    if (g.Link != null) p.Append(Selo(x + w - 22, y + 10, Estilos.GrupoSelo, 13));
                    p.Append("</g>\n");
                }
                p.Append("</g>\n");
            }

            p.Append("<g class=\"setas\">\n");
            foreach (var a in des.Arestas)
            {
                string cor = a.Volta ? Estilos.SetaVolta : Estilos.Seta;
                string d = (a.Volta || a.Estilo == "reta") ? CaminhoReto(a.Pontos) : CaminhoCurvo(a.Pontos, a.Lr ?? lr);
                string tr = (a.Estilo == "inferida" || a.Volta) ? " stroke-dasharray=\"6 4\"" : "";
                p.Append("<path class=\"seta\" data-de=\"" + Esc(a.Origem) + "\" data-para=\"" + Esc(a.Destino) + "\" d=\"" + d + "\" fill=\"none\" stroke=\"" + cor +
                         "\" stroke-width=\"1.5\"" + tr + " marker-end=\"url(#" + (a.Volta ? "seta-volta" : "seta") + ")\"/>\n");
            }
            foreach (var a in des.Arestas)
            {
                if (string.IsNullOrEmpty(a.Rotulo) || !a.PosRotulo.HasValue) continue;
                double x = a.PosRotulo.Value.X, y = a.PosRotulo.Value.Y, w = a.Rotulo.Length * 6.2 + 10;
                bool lado = a.Volta && a.Estilo != "reta";
                p.Append("<g class=\"rotulo\"><rect x=\"" + F(lado ? x : x - w / 2) + "\" y=\"" + F(y - 9) + "\" width=\"" + F(w) + "\" height=\"17\" rx=\"4\" fill=\"#ffffff\" fill-opacity=\"0.92\"/>" +
                         "<text x=\"" + F(lado ? x + 5 : x) + "\" y=\"" + F(y + 4) + "\" font-size=\"11\" text-anchor=\"" + (lado ? "start" : "middle") + "\" fill=\"" +
                         (a.Volta ? Estilos.SetaVolta : Estilos.TextoSuave) + "\">" + Esc(a.Rotulo) + "</text></g>\n");
            }
            p.Append("</g>\n<g class=\"nos\">\n");
            foreach (var n in des.Nos.Values)
            {
                var e = Estilos.De(n.Tipo);
                string extra = n.Link != null ? " data-link=\"" + Esc(n.Link) + "\"" : "";
                p.Append("<g class=\"no\" data-id=\"" + Esc(n.Id) + "\"" + extra + (interativo ? " style=\"cursor:pointer\"" : "") + "><title>" +
                         Esc(n.Rotulo + " (" + e.Nome + ")" + (n.Link != null ? " - clique duas vezes para abrir" : "")) + "</title>");
                p.Append(Forma(n, e));
                double extras = n.Extras.Count > 0 ? n.Extras.Count * Layout.AlturaExtra + 6 : 0;
                double total = n.Linhas.Count * 16 + extras, y0 = n.Cy - total / 2 + 12;
                for (int k = 0; k < n.Linhas.Count; k++)
                {
                    if (Estilos.Esquerda(n.Tipo))
                        p.Append("<text x=\"" + F(n.x + 12) + "\" y=\"" + F(y0 + k * 16) + "\" font-size=\"12.5\" fill=\"" + e.Texto + "\">" + Esc(n.Linhas[k]) + "</text>");
                    else
                        p.Append("<text x=\"" + F(n.Cx) + "\" y=\"" + F(y0 + k * 16) + "\" font-size=\"12.5\" text-anchor=\"middle\" fill=\"" + e.Texto + "\"" +
                                 (Estilos.Negrito(n.Tipo) ? " font-weight=\"600\"" : "") + ">" + Esc(n.Linhas[k]) + "</text>");
                }
                if (n.Extras.Count > 0)
                {
                    double ye = y0 + n.Linhas.Count * 16 + 4;
                    p.Append("<line x1=\"" + F(n.x + 10) + "\" y1=\"" + F(ye - 11) + "\" x2=\"" + F(n.x + n.w - 10) + "\" y2=\"" + F(ye - 11) + "\" stroke=\"" + e.Borda + "\" stroke-opacity=\"0.35\"/>");
                    for (int k = 0; k < n.Extras.Count; k++)
                        p.Append("<text class=\"fila\" x=\"" + F(n.Cx) + "\" y=\"" + F(ye + k * Layout.AlturaExtra) + "\" font-size=\"11\" text-anchor=\"middle\" fill=\"" + e.Texto + "\" fill-opacity=\"0.78\">" + Esc(n.Extras[k]) + "</text>");
                }
                if (n.Link != null) p.Append(Selo(n.x + n.w - 15, n.y + 4, e.Borda));
                p.Append("</g>\n");
            }
            p.Append("</g></g>\n<g class=\"legenda\">");
            double rod = string.IsNullOrEmpty(des.Rodape) ? 0 : Estilos.AlturaRodape;
            double lx = 24, ly = altura - rod - Estilos.AlturaLegenda + 14;
            foreach (var t in tipos)
            {
                var e = Estilos.De(t);
                p.Append("<rect x=\"" + F(lx) + "\" y=\"" + F(ly) + "\" width=\"16\" height=\"12\" rx=\"3\" fill=\"" + e.Fundo + "\" stroke=\"" + e.Borda + "\" stroke-width=\"1.4\"/>");
                p.Append("<text x=\"" + F(lx + 22) + "\" y=\"" + F(ly + 10.5) + "\" font-size=\"11.5\" fill=\"" + Estilos.TextoSuave + "\">" + Esc(e.Nome) + "</text>");
                lx += 22 + e.Nome.Length * 6.6 + 22;
            }
            if (des.Arestas.Any(a => a.Volta))
            {
                p.Append("<path d=\"M" + F(lx) + "," + F(ly + 6) + " L" + F(lx + 22) + "," + F(ly + 6) + "\" stroke=\"" + Estilos.SetaVolta + "\" stroke-width=\"1.5\" stroke-dasharray=\"6 4\" marker-end=\"url(#seta-volta)\"/>");
                p.Append("<text x=\"" + F(lx + 30) + "\" y=\"" + F(ly + 10.5) + "\" font-size=\"11.5\" fill=\"" + Estilos.TextoSuave + "\">Volta / retrabalho</text>");
            }
            p.Append("</g>");
            if (rod > 0)
                p.Append("<line x1=\"24\" y1=\"" + F(altura - rod - 2) + "\" x2=\"" + F(largura - 24) + "\" y2=\"" + F(altura - rod - 2) + "\" stroke=\"#e1e4ea\"/>" +
                         "<text class=\"rodape\" x=\"24\" y=\"" + F(altura - 8) + "\" font-size=\"11\" fill=\"" + Estilos.RoxoEsc + "\">Cartridge: " + Esc(des.Rodape) + "</text>");
            p.Append("</svg>");
            return p.ToString();
        }
    }
}
