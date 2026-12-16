// Informações do aplicativo (aparecem em "Sobre" e em Propriedades → Detalhes do Flowchart.exe).
using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

[assembly: AssemblyTitle("Flowchart")]
[assembly: AssemblyDescription("Fluxogramas do COM (Oracle OSM) a partir dos cartridges .par")]
[assembly: AssemblyCompany("Luanna Oliveira")]
[assembly: AssemblyProduct("Flowchart")]
[assembly: AssemblyCopyright("© 2026 Luanna Oliveira. Todos os direitos reservados.")]
[assembly: AssemblyVersion("3.8.0.0")]
[assembly: AssemblyFileVersion("3.8.0.0")]

namespace OsmFluxos
{
    /// Dados do "Sobre". Para mudar autor, copyright ou datas, altere aqui e nos atributos acima.
    public static class InfoApp
    {
        public const string Nome = "Flowchart";
        public const string Descricao = "Lê os cartridges do COM (Oracle OSM) e gera o fluxograma: fulfillment mode › fulfillment pattern › functions na ordem de execução › fluxos de cada function.";
        public const string Autor = "Luanna Oliveira";
        public const string DataCriacao = "06/11/2026";
        public const string Copyright = "© 2026 Luanna Oliveira. Todos os direitos reservados.";
        public const string Uso = "Uso interno. Tudo roda localmente: nenhum dado dos cartridges é enviado para fora do computador.";
        public const string Tecnologia = "C# · WinForms · .NET Framework 4.8";

        public static string DataCompilacao
        {
            get
            {
                try { return File.GetLastWriteTime(Assembly.GetExecutingAssembly().Location).ToString("dd/MM/yyyy HH:mm"); }
                catch (Exception) { return "-"; }
            }
        }
    }

    /// Janela "Sobre o Flowchart".
    public class JanelaSobre : Form
    {
        public JanelaSobre(Icon icone, float k)
        {
            Func<double, int> px = v => (int)Math.Round(v * k);
            Text = "Sobre o " + InfoApp.Nome;
            Icon = icone;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false; ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Tema.Fundo; ForeColor = Tema.Texto; Font = new Font("Segoe UI", 10.5f);
            AutoScaleMode = AutoScaleMode.None;
            AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Tema.TituloEscuro(this);

            var corpo = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Padding = new Padding(px(26), px(22), px(26), px(18)), BackColor = Tema.Fundo };
            corpo.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            corpo.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            Controls.Add(corpo);

            var logo = new Logo { Size = new Size(px(96), px(96)), Margin = new Padding(0, 0, px(22), 0) };
            corpo.Controls.Add(logo, 0, 0);
            corpo.SetRowSpan(logo, 2);

            var textos = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            Func<string, Font, Color, int, Label> linha = (t, f, c, topo) => new Label
            {
                Text = t, Font = f ?? Font, ForeColor = c, AutoSize = true, MaximumSize = new Size(px(460), 0), Margin = new Padding(0, px(topo), 0, 0)
            };
            textos.Controls.Add(linha(InfoApp.Nome, new Font("Segoe UI Semibold", 20f), Tema.Texto, 0));
            textos.Controls.Add(linha("Versão " + Janela.Versao, new Font("Segoe UI Semibold", 11f), Tema.Destaque, 0));
            textos.Controls.Add(linha(InfoApp.Descricao, null, Tema.Suave, 10));
            textos.Controls.Add(linha("Criado em " + InfoApp.DataCriacao + " por " + InfoApp.Autor, null, Tema.Texto, 14));
            textos.Controls.Add(linha("Esta versão foi compilada em " + InfoApp.DataCompilacao, null, Tema.Suave, 2));
            textos.Controls.Add(linha(InfoApp.Tecnologia, null, Tema.Suave, 2));
            textos.Controls.Add(linha(InfoApp.Uso, null, Tema.Suave, 12));
            textos.Controls.Add(linha(InfoApp.Copyright, new Font("Segoe UI", 10f), Tema.DestaqueClaro, 14));
            corpo.Controls.Add(textos, 1, 0);

            var ok = new Button
            {
                Text = "Fechar", AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = Tema.Destaque, ForeColor = Tema.TextoNoDestaque,
                Font = new Font("Segoe UI Semibold", 10.5f), Padding = new Padding(px(16), px(4), px(16), px(4)), Margin = new Padding(0, px(18), 0, 0),
                Anchor = AnchorStyles.Right, DialogResult = DialogResult.OK, Cursor = Cursors.Hand, UseVisualStyleBackColor = false
            };
            ok.FlatAppearance.BorderSize = 0;
            ok.FlatAppearance.MouseOverBackColor = Tema.DestaqueHover;
            corpo.Controls.Add(ok, 1, 1);
            AcceptButton = ok; CancelButton = ok;
        }
    }
}
