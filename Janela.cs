// Janela do Flowchart (WinForms) – tema escuro, etapas numeradas e ações de gerar com "salvar como".
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace OsmFluxos
{
    /// Item da lista de cartridges: caminho + versão lida do manifest.
    public class ItemPar
    {
        public string Caminho;
        public InfoCartridge Info;
        public ItemPar(string caminho) { Caminho = caminho; Info = InfoCartridge.Ler(caminho); }
        public override string ToString()
        {
            var i = Info;
            string v = i.Versao != null ? "v" + i.Versao + (i.Build != null ? " · build " + i.Build : "") + (i.Data != null ? " · " + i.Data : "") + (i.Osm != null ? " · OSM " + i.Osm : "")
                                        : "versão não encontrada";
            return Path.GetFileName(Caminho.TrimEnd('\\', '/')) + "    [" + v + "]";
        }
    }

    /// TreeView com checkbox sem o bug do Windows em que o clique duplo marca na tela mas não avisa o app.
    public class ArvoreChecks : TreeView
    {
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x203 && CheckBoxes)   // WM_LBUTTONDBLCLK
            {
                var info = HitTest(PointToClient(Cursor.Position));
                if (info.Location == TreeViewHitTestLocations.StateImage) { m.Result = IntPtr.Zero; return; }
            }
            base.WndProc(ref m);
        }
    }

    /// Cores e helpers do tema escuro.
    static class Tema
    {
        // paleta do ícone do Flowchart: azul-marinho #0f172a, azul #60a5fa e branco #f8fafc
        public static readonly Color Fundo = ColorTranslator.FromHtml("#0f172a");
        public static readonly Color Cartao = ColorTranslator.FromHtml("#1e293b");
        public static readonly Color Campo = ColorTranslator.FromHtml("#162033");
        public static readonly Color Borda = ColorTranslator.FromHtml("#334155");
        public static readonly Color Texto = ColorTranslator.FromHtml("#f8fafc");
        public static readonly Color Suave = ColorTranslator.FromHtml("#94a3b8");
        public static readonly Color Destaque = ColorTranslator.FromHtml("#60a5fa");
        public static readonly Color DestaqueClaro = ColorTranslator.FromHtml("#93c5fd");
        public static readonly Color DestaqueHover = ColorTranslator.FromHtml("#7db6fb");
        public static readonly Color TextoNoDestaque = ColorTranslator.FromHtml("#0f172a");
        public static readonly Color Botao = ColorTranslator.FromHtml("#334155");
        public static readonly Color BotaoHover = ColorTranslator.FromHtml("#475569");
        public static readonly Color Verde = ColorTranslator.FromHtml("#34d399");

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        static extern int SetWindowTheme(IntPtr hWnd, string app, string idList);
        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int valor, int tamanho);

        static bool Windows { get { return Environment.OSVersion.Platform == PlatformID.Win32NT; } }

        /// Barras de rolagem e controles nativos no tema escuro do Windows (barras largas e sempre visíveis).
        public static void Escuro(Control c)
        {
            if (!Windows) return;
            Action aplicar = () => { try { SetWindowTheme(c.Handle, "DarkMode_Explorer", null); } catch (Exception) { } };
            if (c.IsHandleCreated) aplicar(); else c.HandleCreated += (s, e) => aplicar();
        }

        /// Barra de título escura (Windows 10 20H1+ / 11).
        public static void TituloEscuro(Form f)
        {
            if (!Windows) return;
            f.HandleCreated += (s, e) =>
            {
                try
                {
                    int sim = 1;
                    if (DwmSetWindowAttribute(f.Handle, 20, ref sim, 4) != 0) DwmSetWindowAttribute(f.Handle, 19, ref sim, 4);
                }
                catch (Exception) { }
            };
        }
    }

    /// Logo do Flowchart no cabeçalho, desenhado em alta qualidade.
    public class Logo : Control
    {
        readonly Image imagem;

        public Logo()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            try
            {
                var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("OsmFluxos.marca.png");
                if (s != null) imagem = Image.FromStream(s);
            }
            catch (Exception) { }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (imagem == null) return;
            e.Graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            e.Graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.HighQuality;
            int lado = Math.Min(Width, Height);
            e.Graphics.DrawImage(imagem, new Rectangle((Width - lado) / 2, (Height - lado) / 2, lado, lado));
        }
    }

    public class Janela : Form
    {
        public const string Versao = "3.8";

        readonly ListBox lista = new ListBox();
        readonly ArvoreChecks arvore = new ArvoreChecks();
        readonly TextBox busca = new TextBox(), logTxt = new TextBox(), parAnterior = new TextBox(), repositorio = new TextBox();
        readonly Label infoFluxos = new Label(), rodape = new Label(), salvoEm = new Label();
        readonly CheckBox paginasProcess = new CheckBox(), externos = new CheckBox();
        Button btHtml, btDrawio, btInsp, btLer, btAbrirArq, btAbrirPasta;
        Panel rolagem;
        TableLayoutPanel corpo;
        string ultimoArquivo;

        Dictionary<string, object> cfg;
        Carga carga;
        List<ItemFluxo> fluxos = new List<ItemFluxo>();
        readonly List<string> escolhidos = new List<string>();
        List<string> visiveis = new List<string>();
        bool reconstruindo;

        /// Fator de escala da tela (100% = 1, 150% = 1,5). Todos os tamanhos em pixels passam por Px().
        static float K = 1f;
        static int Px(double v) { return (int)Math.Round(v * K); }
        static Size Px(double w, double h) { return new Size(Px(w), Px(h)); }
        static Padding Pd(double l, double t, double r, double b) { return new Padding(Px(l), Px(t), Px(r), Px(b)); }

        static readonly Font FonteBase = new Font("Segoe UI", 10f);
        static readonly Font FonteTitulo = new Font("Segoe UI Semibold", 12f);
        static readonly Font FonteBotao = new Font("Segoe UI Semibold", 10f);

        // ------------------------------------------------------------ config

        static string ArquivoConfig
        {
            get
            {
                string pasta = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Flowchart");
                Directory.CreateDirectory(pasta);
                return Path.Combine(pasta, "config.json");
            }
        }

        static Dictionary<string, object> LerConfig()
        {
            try { return (Dictionary<string, object>)new JavaScriptSerializer().DeserializeObject(File.ReadAllText(ArquivoConfig)); }
            catch (Exception) { return new Dictionary<string, object>(); }
        }

        void SalvarConfig()
        {
            try { File.WriteAllText(ArquivoConfig, new JavaScriptSerializer().Serialize(cfg)); } catch (Exception) { }
        }

        string Cfg(string k, string padrao) { object v; return cfg.TryGetValue(k, out v) && v is string ? (string)v : padrao; }

        List<string> CfgLista(string k)
        {
            object v;
            if (cfg.TryGetValue(k, out v) && v is System.Collections.IEnumerable && !(v is string))
                return ((System.Collections.IEnumerable)v).Cast<object>().Select(Convert.ToString).ToList();
            return null;
        }

        // ------------------------------------------------------------ componentes visuais

        static Button Botao(string texto, EventHandler acao, bool principal = false)
        {
            var b = new Button
            {
                Text = texto, AutoSize = true, FlatStyle = FlatStyle.Flat, Padding = Pd(12, 4, 12, 4), Margin = Pd(0, 0, 8, 6),
                BackColor = principal ? Tema.Destaque : Tema.Botao, ForeColor = principal ? Tema.TextoNoDestaque : Tema.Texto, UseVisualStyleBackColor = false,
                Font = principal ? FonteBotao : FonteBase, Cursor = Cursors.Hand, MinimumSize = Px(0, 34)
            };
            b.FlatAppearance.BorderSize = 0;
            b.FlatAppearance.MouseOverBackColor = principal ? Tema.DestaqueHover : Tema.BotaoHover;
            b.FlatAppearance.MouseDownBackColor = principal ? Tema.DestaqueClaro : Tema.Borda;
            b.EnabledChanged += (s, e) => { b.BackColor = !b.Enabled ? Tema.Campo : principal ? Tema.Destaque : Tema.Botao; b.ForeColor = !b.Enabled ? Tema.Suave : principal ? Tema.TextoNoDestaque : Tema.Texto; };
            b.Click += acao;
            return b;
        }

        /// Título de etapa: círculo com número + texto.
        static Control Etapa(string numero, string texto, string dica)
        {
            var p = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Pd(0, 8, 0, 3), BackColor = Color.Transparent };
            var n = new Label
            {
                Text = numero, Size = Px(26, 26), TextAlign = ContentAlignment.MiddleCenter, BackColor = Tema.Destaque, ForeColor = Tema.TextoNoDestaque,
                Font = new Font("Segoe UI", 10f, FontStyle.Bold), Margin = new Padding(0, 0, 10, 0)
            };
            var t = new Label { Text = texto, AutoSize = true, Font = FonteTitulo, ForeColor = Tema.Texto, Margin = new Padding(0, 3, 12, 0) };
            var d = new Label { Text = dica, AutoSize = true, ForeColor = Tema.Suave, Margin = new Padding(0, 6, 0, 0) };
            p.Controls.Add(n); p.Controls.Add(t); p.Controls.Add(d);
            return p;
        }

        static void Campo(Control c)
        {
            c.BackColor = Tema.Campo; c.ForeColor = Tema.Texto; c.Font = FonteBase;
            var tb = c as TextBox; if (tb != null) tb.BorderStyle = BorderStyle.FixedSingle;
            var lb = c as ListBox; if (lb != null) lb.BorderStyle = BorderStyle.FixedSingle;
            var tv = c as TreeView; if (tv != null) tv.BorderStyle = BorderStyle.FixedSingle;
            Tema.Escuro(c);
        }

        static CheckBox Opcao(CheckBox cb, string texto, bool marcado)
        {
            cb.Text = texto; cb.AutoSize = true; cb.Checked = marcado; cb.ForeColor = Tema.Texto; cb.Font = FonteBase;
            cb.Margin = Pd(0, 2, 20, 2); cb.Cursor = Cursors.Hand;
            return cb;
        }

        // ------------------------------------------------------------ montagem da tela

        public Janela()
        {
            cfg = LerConfig();
            Text = "Flowchart";
            BackColor = Tema.Fundo; ForeColor = Tema.Texto; Font = FonteBase;
            AutoScaleMode = AutoScaleMode.None;   // a escala é feita à mão (Px), as fontes em pontos já acompanham a tela
            try { using (var g = CreateGraphics()) K = Math.Max(1f, g.DpiX / 96f); } catch (Exception) { K = 1f; }
            var area = Screen.FromPoint(Cursor.Position).WorkingArea;
            MinimumSize = new Size(Math.Min(Px(640), area.Width), Math.Min(Px(500), area.Height));
            // tamanho de janela comum (não ocupa a tela toda), um pouco mais larga por causa das opções
            Size = new Size(Math.Min(Px(900), (int)(area.Width * 0.9)), Math.Min(Px(830), (int)(area.Height * 0.92)));
            StartPosition = FormStartPosition.CenterScreen;
            Tema.TituloEscuro(this);
            // o mesmo ícone do exe e dos atalhos (logo do Flowchart)
            try
            {
                using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("OsmFluxos.icone.ico"))
                    if (s != null) Icon = new Icon(s); else Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch (Exception) { try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch (Exception) { } }

            // a janela inteira rola quando fica menor que o conteúdo (em vez de cortar botões e esconder a lista)
            rolagem = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Tema.Fundo, AutoScrollMinSize = Px(700, 640) };
            Tema.Escuro(rolagem);
            Controls.Add(rolagem);
            corpo = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = Pd(20, 10, 20, 10), BackColor = Tema.Fundo };
            rolagem.Controls.Add(corpo);
            Action<Control, SizeType, float> add = (c, tipo, alt) =>
            {
                corpo.RowStyles.Add(new RowStyle(tipo, alt));
                c.Dock = DockStyle.Fill;
                corpo.Controls.Add(c);
            };

            // cabeçalho
            var cab = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Pd(0, 0, 0, 2) };
            var logo = new Logo { Size = Px(46, 46), Margin = Pd(0, 2, 12, 0) };
            cab.Controls.Add(logo);
            var textos = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Margin = new Padding(0, 2, 0, 0) };
            textos.Controls.Add(new Label { Text = "Flowchart", AutoSize = true, Font = new Font("Segoe UI Semibold", 16f), ForeColor = Tema.Texto, Margin = new Padding(0) });
            textos.Controls.Add(new Label { Text = "Fulfillment mode  ›  fulfillment pattern  ›  functions na ordem  ›  fluxos de cada function", AutoSize = true, ForeColor = Tema.Suave, Margin = new Padding(2, 0, 0, 0) });
            cab.Controls.Add(textos);
            add(cab, SizeType.AutoSize, 0);

            // 1. cartridges
            add(Etapa("1", "Cartridges (.par)", "a versão de cada um aparece entre colchetes"), SizeType.AutoSize, 0);
            var linhaPar = new TableLayoutPanel { ColumnCount = 2 };
            linhaPar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            linhaPar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            linhaPar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Px(330)));
            Campo(lista);
            lista.Dock = DockStyle.Fill; lista.SelectionMode = SelectionMode.MultiExtended; lista.IntegralHeight = false;
            lista.HorizontalScrollbar = false; lista.ScrollAlwaysVisible = true;
            linhaPar.Controls.Add(lista, 0, 0);
            var dicaLista = new ToolTip();
            int ultimoIndice = -1;
            lista.MouseMove += (s, e) =>
            {
                int i = lista.IndexFromPoint(e.Location);
                if (i == ultimoIndice) return;
                ultimoIndice = i;
                var it = i >= 0 && i < lista.Items.Count ? lista.Items[i] as ItemPar : null;
                dicaLista.SetToolTip(lista, it != null ? it.Caminho : "");
            };
            var botoesPar = new TableLayoutPanel { ColumnCount = 2, RowCount = 2, Dock = DockStyle.Fill, Margin = Pd(12, 0, 0, 0) };
            botoesPar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50)); botoesPar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            botoesPar.RowStyles.Add(new RowStyle(SizeType.Percent, 50)); botoesPar.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
            foreach (var b in new[] {
                Botao("+  Adicionar .par", (s, e) => AddPar()), Botao("+  Adicionar pasta", (s, e) => AddPasta()),
                Botao("Remover", (s, e) => { foreach (var i in lista.SelectedIndices.Cast<int>().OrderByDescending(x => x)) lista.Items.RemoveAt(i); ListaMudou(); }),
                Botao("Limpar lista", (s, e) => { lista.Items.Clear(); ListaMudou(); }) })
            { b.AutoSize = false; b.Dock = DockStyle.Fill; b.Margin = Pd(0, 0, 8, 8); b.MinimumSize = Size.Empty; b.Padding = Pd(4, 2, 4, 2); botoesPar.Controls.Add(b); }
            linhaPar.Controls.Add(botoesPar, 1, 0);
            add(linhaPar, SizeType.Absolute, Px(84));
            foreach (var c in CfgLista("entradas") ?? new List<string>()) if (File.Exists(c) || Directory.Exists(c)) lista.Items.Add(new ItemPar(c));

            // 2. fluxos
            var cabFluxos = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
            cabFluxos.Controls.Add(Etapa("2", "Escolha os fluxos", ""));
            btLer = Botao("Ler fluxos dos .par", (s, e) => LerFluxos(), true); btLer.Margin = Pd(0, 6, 14, 2);
            cabFluxos.Controls.Add(btLer);
            infoFluxos.AutoSize = true; infoFluxos.ForeColor = Tema.Suave; infoFluxos.Margin = Pd(0, 14, 0, 0);
            infoFluxos.Text = "Clique em \"Ler fluxos dos .par\" para listar os fulfillment modes e patterns.";
            cabFluxos.Controls.Add(infoFluxos);
            add(cabFluxos, SizeType.AutoSize, 0);

            var linhaBusca = new TableLayoutPanel { ColumnCount = 4, Height = Px(44) };
            linhaBusca.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            linhaBusca.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            linhaBusca.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            linhaBusca.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            linhaBusca.Controls.Add(new Label { Text = "Buscar", AutoSize = true, ForeColor = Tema.Suave, Margin = Pd(0, 8, 10, 0) }, 0, 0);
            Campo(busca); busca.Dock = DockStyle.Fill; busca.Margin = Pd(0, 5, 12, 0);
            busca.TextChanged += (s, e) => MostrarFluxos();
            linhaBusca.Controls.Add(busca, 1, 0);
            linhaBusca.Controls.Add(Botao("Marcar visíveis", (s, e) => { foreach (var i in visiveis) if (!escolhidos.Contains(i)) escolhidos.Add(i); MostrarFluxos(); }), 2, 0);
            linhaBusca.Controls.Add(Botao("Desmarcar todos", (s, e) => { escolhidos.Clear(); MostrarFluxos(); }), 3, 0);
            add(linhaBusca, SizeType.Absolute, Px(46));

            Campo(arvore);
            arvore.CheckBoxes = true; arvore.HideSelection = false; arvore.ShowLines = false; arvore.FullRowSelect = true;
            arvore.ItemHeight = Px(26); arvore.Indent = Px(24); arvore.LineColor = Tema.Borda; arvore.Scrollable = true;
            arvore.AfterCheck += (s, e) =>
            {
                if (reconstruindo) return;
                reconstruindo = true;
                try
                {
                    if (e.Node.Tag == null)
                        foreach (TreeNode f in e.Node.Nodes) { f.Checked = e.Node.Checked; Marcar((string)f.Tag, f.Checked); }
                    else
                    {
                        Marcar((string)e.Node.Tag, e.Node.Checked);
                        if (e.Node.Parent != null) e.Node.Parent.Checked = e.Node.Parent.Nodes.Cast<TreeNode>().All(f => f.Checked);
                    }
                }
                finally { reconstruindo = false; }
                AtualizarInfo();
            };
            add(arvore, SizeType.Percent, 100);

            var opcoes = new FlowLayoutPanel { AutoSize = true, Margin = Pd(0, 8, 0, 0) };
            opcoes.Controls.Add(Opcao(externos, "Mostrar dependências de outros patterns (caixas cinza)", Cfg("externos", "sim") == "sim"));
            opcoes.Controls.Add(Opcao(paginasProcess, "Incluir a página de cada process com as tasks (detalhe técnico)", Cfg("paginas_process", "nao") == "sim"));
            add(opcoes, SizeType.AutoSize, 0);

            // comparação com a versão anterior e histórico do repositório (opcionais, só na página HTML)
            var comparar = new TableLayoutPanel { ColumnCount = 4, RowCount = 2, AutoSize = true, Margin = Pd(0, 6, 0, 0) };
            comparar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            comparar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            comparar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            comparar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var dicaComp = new ToolTip();
            Action<int, string, TextBox, string, string, Action> linhaComp = (linha, rotulo, caixa, chave, vazio, escolher) =>
            {
                comparar.Controls.Add(new Label { Text = rotulo, AutoSize = true, ForeColor = Tema.Suave, Margin = Pd(0, 8, 10, 0) }, 0, linha);
                Campo(caixa); caixa.ReadOnly = true; caixa.Dock = DockStyle.Fill; caixa.Margin = Pd(0, 4, 8, 4);
                caixa.Text = Cfg(chave, "");
                if (caixa.Text.Length > 0 && !File.Exists(caixa.Text) && !Directory.Exists(caixa.Text)) caixa.Text = "";
                dicaComp.SetToolTip(caixa, vazio);
                comparar.Controls.Add(caixa, 1, linha);
                var bt = Botao("Escolher…", (s2, e2) => escolher()); bt.Margin = Pd(0, 2, 6, 2);
                var bx = Botao("Limpar", (s2, e2) => { caixa.Text = ""; cfg[chave] = ""; SalvarConfig(); }); bx.Margin = Pd(0, 2, 0, 2);
                comparar.Controls.Add(bt, 2, linha); comparar.Controls.Add(bx, 3, linha);
            };
            linhaComp(0, "Comparar com o .par anterior", parAnterior, "par_anterior",
                "Opcional. Mostra na página HTML o que mudou em relação a esta versão: processes, tasks, ligações, filas, automações, XQuery e orquestração.",
                () =>
                {
                    using (var d = new OpenFileDialog { Title = "Escolha o .par da versão anterior", Filter = "Cartridge OSM (*.par)|*.par|Zip (*.zip)|*.zip|Todos (*.*)|*.*" })
                        if (d.ShowDialog(this) == DialogResult.OK) { parAnterior.Text = d.FileName; cfg["par_anterior"] = d.FileName; SalvarConfig(); }
                });
            linhaComp(1, "Histórico do repositório (Git/SVN)", repositorio, "repositorio",
                "Opcional. Pasta do projeto do Design Studio dentro de um repositório Git ou SVN: cada process mostra os últimos commits (data, autor, mensagem e diff). Precisa do git/svn instalado.",
                () =>
                {
                    using (var d = new FolderBrowserDialog { Description = "Pasta do projeto do Design Studio (dentro de um repositório Git ou SVN)" })
                        if (d.ShowDialog(this) == DialogResult.OK) { repositorio.Text = d.SelectedPath; cfg["repositorio"] = d.SelectedPath; SalvarConfig(); }
                });
            add(comparar, SizeType.AutoSize, 0);

            // 3. gerar
            add(Etapa("3", "Gerar", "escolha o formato e onde salvar o arquivo"), SizeType.AutoSize, 0);
            var acoes = new FlowLayoutPanel { AutoSize = true, WrapContents = true };
            btHtml = Botao("Gerar página HTML…", (s, e) => Gerar("html"), true);
            btDrawio = Botao("Gerar draw.io…", (s, e) => Gerar("drawio"), true);
            btInsp = Botao("Inspecionar estrutura…", (s, e) => Inspecionar());
            var tt = new ToolTip();
            tt.SetToolTip(btHtml, "Página interativa (abre no navegador): busca, zoom, detalhes e a aba \"Fluxo de um pedido\".");
            tt.SetToolTip(btDrawio, "Arquivo editável no draw.io / diagrams.net (exporta para Visio em Arquivo → Exportar como → VSDX).");
            tt.SetToolTip(btInsp, "Relatório só com os nomes dos elementos XML do .par, para ajustar as regras.");
            acoes.Controls.Add(btHtml); acoes.Controls.Add(btDrawio); acoes.Controls.Add(btInsp);
            add(acoes, SizeType.AutoSize, 0);

            var resultado = new TableLayoutPanel { ColumnCount = 3, AutoSize = true, BackColor = Tema.Cartao, Padding = Pd(10, 6, 10, 0), Margin = Pd(0, 2, 0, 6) };
            resultado.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            resultado.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            resultado.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            salvoEm.AutoSize = true; salvoEm.ForeColor = Tema.Suave; salvoEm.Margin = Pd(0, 8, 12, 0); salvoEm.Text = "Nenhum arquivo gerado ainda.";
            salvoEm.MaximumSize = new Size(Px(560), 0);
            resultado.Controls.Add(salvoEm, 0, 0);
            btAbrirArq = Botao("Abrir arquivo", (s, e) => { if (ultimoArquivo != null) Abrir(ultimoArquivo); });
            btAbrirPasta = Botao("Abrir pasta", (s, e) => { if (ultimoArquivo != null) AbrirPasta(ultimoArquivo); });
            btAbrirArq.Enabled = btAbrirPasta.Enabled = false;
            resultado.Controls.Add(btAbrirArq, 1, 0); resultado.Controls.Add(btAbrirPasta, 2, 0);
            add(resultado, SizeType.AutoSize, 0);

            Campo(logTxt);
            logTxt.Multiline = true; logTxt.ReadOnly = true; logTxt.ScrollBars = ScrollBars.Vertical; logTxt.Font = new Font("Consolas", 9.5f);
            add(logTxt, SizeType.Absolute, Px(56));

            // rodapé no padrão das ferramentas internas: linha, versão/data/copyright à esquerda, "Sobre" à direita
            add(new Panel { Dock = DockStyle.Fill, BackColor = Tema.Borda, Margin = Pd(0, 8, 0, 6) }, SizeType.Absolute, Px(1) + Px(14));
            var pe = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0) };
            pe.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            pe.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            rodape.AutoSize = true; rodape.Margin = Pd(0, 4, 12, 0); rodape.MaximumSize = new Size(Px(700), 0);
            pe.Controls.Add(rodape, 0, 0);
            var btSobre = Botao("Sobre", (s, e) => AbrirSobre());
            btSobre.Anchor = AnchorStyles.Right; btSobre.Margin = new Padding(0); btSobre.MinimumSize = Px(0, 30);
            new ToolTip().SetToolTip(btSobre, "Versão, data de criação e copyright (F1)");
            pe.Controls.Add(btSobre, 1, 0);
            AtualizarRodape(null);
            add(pe, SizeType.AutoSize, 0);
            KeyPreview = true;
            KeyDown += (s, e) => { if (e.KeyCode == Keys.F1) { e.Handled = true; AbrirSobre(); } };
        }

        /// Tamanho mínimo do conteúdo: tudo o que não é a lista de fluxos + espaço para ~6 linhas dela.
        /// Abaixo disso a janela rola, em vez de espremer a lista ou sobrepor as partes.
        void AjustarMinimo()
        {
            if (corpo == null || rolagem == null) return;
            int fixo = corpo.Padding.Vertical;
            foreach (Control c in corpo.Controls)
            {
                if (c == arvore) continue;
                fixo += Math.Max(c.Height, c.PreferredSize.Height) + c.Margin.Vertical;
            }
            // largura mínima pequena: a rolagem horizontal só aparece se a janela ficar realmente estreita
            var min = new Size(Px(700), fixo + Px(110));
            if (rolagem.AutoScrollMinSize != min) rolagem.AutoScrollMinSize = min;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            AjustarMinimo();
            PerformLayout();
        }

        void AbrirSobre()
        {
            using (var f = new JanelaSobre(Icon, K)) f.ShowDialog(this);
        }

        void AtualizarRodape(Carga c)
        {
            string app = "Versão " + Versao + " · Criado em " + InfoApp.DataCriacao + " · © 2026 " + InfoApp.Autor;
            bool tem = c != null && c.Versoes.Count > 0;
            rodape.Text = tem ? app + Environment.NewLine + "Cartridge: " + c.ResumoVersoes : app;
            AjustarMinimo();
            rodape.ForeColor = Tema.Suave;
        }

        // ------------------------------------------------------------ lista de .par

        void AddPar()
        {
            using (var d = new OpenFileDialog { Title = "Escolha os cartridges", Multiselect = true, Filter = "Cartridge OSM (*.par)|*.par|Zip (*.zip)|*.zip|XML (*.xml)|*.xml|Todos (*.*)|*.*" })
                if (d.ShowDialog(this) == DialogResult.OK)
                {
                    foreach (var f in d.FileNames) if (!Entradas().Contains(f)) lista.Items.Add(new ItemPar(f));
                    ListaMudou();
                }
        }

        void AddPasta()
        {
            using (var d = new FolderBrowserDialog { Description = "Pasta com os .par (ou um .par extraído)" })
                if (d.ShowDialog(this) == DialogResult.OK && !Entradas().Contains(d.SelectedPath))
                {
                    lista.Items.Add(new ItemPar(d.SelectedPath));
                    ListaMudou();
                }
        }

        void ListaMudou()
        {
            // lembra a lista atual (vazia inclusive) para a próxima vez que o app abrir
            cfg["entradas"] = Entradas(); SalvarConfig();
            if (carga == null) return;
            carga = null; fluxos.Clear(); escolhidos.Clear();
            AtualizarRodape(null);
            MostrarFluxos();
            infoFluxos.Text = "A lista de .par mudou. Clique em \"Ler fluxos dos .par\" de novo.";
        }

        List<string> Entradas() { return lista.Items.Cast<object>().Select(o => o is ItemPar ? ((ItemPar)o).Caminho : o.ToString()).ToList(); }

        // ------------------------------------------------------------ fluxos

        internal void LerFluxos()
        {
            var entradas = Entradas();
            if (entradas.Count == 0) { MessageBox.Show(this, "Adicione pelo menos um .par.", "Flowchart"); return; }
            cfg["entradas"] = entradas; SalvarConfig();
            Rodar(() =>
            {
                var c = Gerador.Carregar(entradas, Regras.Carregar(), Log);
                var itens = Gerador.ListarFluxos(c);
                Invoke(new Action(() =>
                {
                    carga = c; fluxos = itens;
                    AtualizarRodape(c);
                    var validos = new HashSet<string>(itens.Select(i => i.Id));
                    escolhidos.Clear();
                    escolhidos.AddRange((CfgLista("escolhidos") ?? new List<string>()).Where(validos.Contains));
                    MostrarFluxos();
                }));
                if (itens.Count == 0) Log("Nenhum fluxo reconhecido. Use \"Inspecionar estrutura\" e mande o relatório para ajustar as regras.");
                else if (itens[0].Tipo == "Process")
                    Log("ATENÇÃO: não encontrei fulfillment patterns, então a lista mostra os processes. Se a orquestração fica em outro cartridge, " +
                        "adicione esse .par também. Se não, use \"Inspecionar estrutura\" e mande o relatório.");
                else Log(itens.Count + " fluxo(s) encontrados. Marque na lista quais gerar.");
            });
        }

        void Marcar(string id, bool marcado)
        {
            if (marcado) { if (!escolhidos.Contains(id)) escolhidos.Add(id); }
            else escolhidos.Remove(id);
        }

        /// Árvore: fulfillment mode > patterns. A busca filtra pelo nome do mode ou do pattern.
        void MostrarFluxos()
        {
            reconstruindo = true;
            var abertos = new HashSet<string>(arvore.Nodes.Cast<TreeNode>().Where(n => n.IsExpanded).Select(n => n.Name));
            arvore.BeginUpdate();
            arvore.Nodes.Clear();
            visiveis = new List<string>();
            string termo = busca.Text.Trim().ToLowerInvariant();
            var negrito = new Font(FonteBase, FontStyle.Bold);
            foreach (var grupo in fluxos.GroupBy(f => f.Modo ?? ""))
            {
                bool modoCasa = termo.Length > 0 && grupo.Key.ToLowerInvariant().Contains(termo);
                var itens = grupo.Where(it => termo.Length == 0 || modoCasa || it.Nome.ToLowerInvariant().Contains(termo)).ToList();
                if (itens.Count == 0) continue;
                TreeNodeCollection destino = arvore.Nodes;
                TreeNode pai = null;
                if (grupo.Key.Length > 0)
                {
                    pai = new TreeNode(grupo.Key + "   (" + grupo.Count() + " pattern(s))") { Name = grupo.Key, NodeFont = negrito, ForeColor = Tema.DestaqueClaro };
                    arvore.Nodes.Add(pai);
                    destino = pai.Nodes;
                }
                foreach (var it in itens)
                {
                    visiveis.Add(it.Id);
                    string sufixo = it.Tipo == "Pattern" ? it.Qtd + " function(s)" : it.Qtd + " task(s)";
                    destino.Add(new TreeNode(it.Nome + "   (" + sufixo + ")") { Tag = it.Id, Checked = escolhidos.Contains(it.Id), ForeColor = Tema.Texto });
                }
                if (pai != null)
                {
                    pai.Checked = pai.Nodes.Cast<TreeNode>().All(n => n.Checked);
                    if (termo.Length > 0 || abertos.Contains(grupo.Key)) pai.Expand();
                }
            }
            arvore.EndUpdate();
            reconstruindo = false;
            AtualizarInfo();
        }

        string ModoCompleto()
        {
            var modos = escolhidos.Select(id => fluxos.FirstOrDefault(f => f.Id == id)).Where(f => f != null).Select(f => f.Modo).Distinct().ToList();
            if (modos.Count != 1 || modos[0] == null) return null;
            return fluxos.Count(f => f.Modo == modos[0]) == escolhidos.Count ? modos[0] : null;
        }

        string TituloDe(string id) { var it = fluxos.FirstOrDefault(f => f.Id == id); return it != null ? it.Titulo : id; }

        void AtualizarInfo()
        {
            if (carga == null) return;
            int n = escolhidos.Count, total = fluxos.Count;
            string modo = ModoCompleto();
            int nModos = fluxos.Select(f => f.Modo).Where(m => m != null).Distinct().Count();
            infoFluxos.Text = n == 0 ? total + " fluxo(s) em " + nModos + " fulfillment mode(s). Nenhum marcado."
                            : n == 1 ? "Marcado: " + TituloDe(escolhidos[0])
                            : modo != null ? "Marcado: fulfillment mode " + modo + " inteiro (" + n + " patterns)"
                            : n + " de " + total + " fluxo(s) marcados.";
            infoFluxos.ForeColor = n > 0 ? Tema.Verde : Tema.Suave;
        }

        /// Nome sugerido para o arquivo, a partir do que está marcado.
        string NomeSugerido()
        {
            int n = escolhidos.Count;
            string modo = ModoCompleto();
            string nome = n == 1 ? TituloDe(escolhidos[0]).Replace(" › ", " - ") : modo != null ? modo : n == 0 ? "Fluxos COM - todos" : "Fluxos COM";
            var v = carga != null && carga.Versoes.Count == 1 ? carga.Versoes[0] : null;
            if (v != null && v.Versao != null) nome += " - v" + v.Versao;
            return Gerador.NomeArquivo(nome);
        }

        void SincronizarMarcados()
        {
            foreach (TreeNode raiz in arvore.Nodes)
            {
                if (raiz.Tag != null) Marcar((string)raiz.Tag, raiz.Checked);
                foreach (TreeNode f in raiz.Nodes) if (f.Tag != null) Marcar((string)f.Tag, f.Checked);
            }
        }

        // ------------------------------------------------------------ execução

        void Log(string texto)
        {
            if (InvokeRequired) { BeginInvoke(new Action<string>(Log), texto); return; }
            logTxt.AppendText(texto + Environment.NewLine);
        }

        void Rodar(Action trabalho)
        {
            foreach (var b in new[] { btHtml, btDrawio, btInsp, btLer }) b.Enabled = false;
            logTxt.Clear();
            Cursor = Cursors.WaitCursor;
            var t = new Thread(() =>
            {
                try { trabalho(); }
                catch (Exception ex) { Log("ERRO: " + ex.Message); Log(ex.ToString()); }
                finally
                {
                    BeginInvoke(new Action(() => { foreach (var b in new[] { btHtml, btDrawio, btInsp, btLer }) b.Enabled = true; Cursor = Cursors.Default; }));
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        string PastaInicial()
        {
            string p = Cfg("pasta", null);
            return p != null && Directory.Exists(p) ? p : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        }

        /// Pergunta onde salvar. Devolve null se cancelar.
        string PerguntarOndeSalvar(string titulo, string filtro, string extensao, string nome)
        {
            using (var d = new SaveFileDialog { Title = titulo, Filter = filtro, DefaultExt = extensao, AddExtension = true, OverwritePrompt = true,
                                               InitialDirectory = PastaInicial(), FileName = nome + "." + extensao })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return null;
                cfg["pasta"] = Path.GetDirectoryName(d.FileName);
                SalvarConfig();
                return d.FileName;
            }
        }

        internal void Gerar(string formato)
        {
            var entradas = Entradas();
            if (entradas.Count == 0) { MessageBox.Show(this, "Adicione pelo menos um .par (etapa 1).", "Flowchart"); return; }
            if (carga != null) SincronizarMarcados();
            if (carga != null && escolhidos.Count == 0 && fluxos.Count > 0 &&
                MessageBox.Show(this, "Nenhum fluxo está marcado na lista.\n\nGerar TODOS os " + fluxos.Count + " fluxos?", "Flowchart",
                                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;
            string caminho = formato == "html"
                ? PerguntarOndeSalvar("Salvar página HTML", "Página HTML (*.html)|*.html", "html", NomeSugerido())
                : PerguntarOndeSalvar("Salvar arquivo draw.io", "Diagrama draw.io (*.drawio)|*.drawio", "drawio", NomeSugerido());
            if (caminho == null) return;
            GerarEm(formato, caminho);
        }

        /// Gera direto num caminho (também usado pelos testes).
        internal void GerarEm(string formato, string caminho)
        {
            var entradas = Entradas();
            var sel = escolhidos.ToList();
            bool paginas = paginasProcess.Checked, mostrarExt = externos.Checked;
            var extras = new Extras { ParAnterior = parAnterior.Text.Trim(), Repositorio = repositorio.Text.Trim() };
            cfg["entradas"] = entradas;
            cfg["externos"] = mostrarExt ? "sim" : "nao";
            cfg["paginas_process"] = paginas ? "sim" : "nao";
            cfg["escolhidos"] = sel;
            SalvarConfig();
            var c = carga;
            Rodar(() =>
            {
                if (c == null || !c.Caminhos.SequenceEqual(entradas)) c = Gerador.Carregar(entradas, Regras.Carregar(), Log);
                Log(sel.Count == 0 ? "Gerando todos os fluxos..." : "Gerando " + sel.Count + " fluxo(s): " + string.Join(", ", sel.Select(TituloDe)));
                string feito = Gerador.GerarArquivo(c, caminho, formato, sel, paginas, mostrarExt, Log, extras);
                if (feito == null) return;
                Log(Environment.NewLine + (formato == "html" ? "Página HTML salva em: " : "Arquivo draw.io salvo em: ") + feito);
                BeginInvoke(new Action(() => Concluido(feito, formato)));
            });
        }

        void Concluido(string arquivo, string formato)
        {
            ultimoArquivo = arquivo;
            salvoEm.Text = "Salvo:  " + arquivo;
            salvoEm.ForeColor = Tema.Verde;
            btAbrirArq.Enabled = btAbrirPasta.Enabled = true;
            if (formato == "html") Abrir(arquivo);
        }

        void Inspecionar()
        {
            var entradas = Entradas();
            if (entradas.Count == 0) { MessageBox.Show(this, "Adicione pelo menos um .par (etapa 1).", "Flowchart"); return; }
            var r = MessageBox.Show(this,
                "O relatório lista só os nomes dos elementos e atributos dos XML, sem os valores.\n\n" +
                "Quer incluir também até 3 exemplos de valor por campo? (Ajuda a ajustar as regras, mas aí o relatório passa a ter nomes de tasks e outros dados do cartridge.)",
                "Inspecionar estrutura", MessageBoxButtons.YesNoCancel);
            if (r == DialogResult.Cancel) return;
            bool exemplos = r == DialogResult.Yes;
            string caminho = PerguntarOndeSalvar("Salvar relatório de estrutura", "Texto (*.txt)|*.txt", "txt", "estrutura do cartridge");
            if (caminho == null) return;
            Rodar(() =>
            {
                string feito = Gerador.InspecionarPara(entradas, caminho, exemplos, Log);
                BeginInvoke(new Action(() => { Concluido(feito, "txt"); Abrir(feito); }));
            });
        }

        static void Abrir(string caminho)
        {
            try { Process.Start(new ProcessStartInfo(caminho) { UseShellExecute = true }); }
            catch (Exception) { AbrirPasta(caminho); }
        }

        static void AbrirPasta(string arquivo)
        {
            try { Process.Start("explorer.exe", "/select,\"" + arquivo + "\""); }
            catch (Exception) { try { Process.Start(new ProcessStartInfo(Path.GetDirectoryName(arquivo)) { UseShellExecute = true }); } catch (Exception) { } }
        }
    }

    static class Programa
    {
        [DllImport("user32.dll")]
        static extern bool SetProcessDPIAware();

        [STAThread]
        static void Main()
        {
            if (Environment.OSVersion.Platform == PlatformID.Win32NT) { try { SetProcessDPIAware(); } catch (Exception) { } }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new Janela());
        }
    }
}
