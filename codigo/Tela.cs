// LightzBot - interface
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace LightzBot
{
    class Opcao { public int Id; public string Txt; public override string ToString() { return Txt; } }

    class PainelMapa : Panel
    {
        public Bot Bot; Bitmap fundo; string nome = "";
        public PainelMapa() { DoubleBuffered = true; BackColor = Color.FromArgb(24, 27, 32); ResizeRedraw = true; }
        void Fundo(string n)
        {
            nome = n; if (fundo != null) fundo.Dispose(); fundo = null; var m = Dados.AbrirMapa(n); if (m == null) return;
            fundo = new Bitmap(m.W, m.H, PixelFormat.Format24bppRgb);
            var bd = fundo.LockBits(new Rectangle(0, 0, m.W, m.H), ImageLockMode.WriteOnly, fundo.PixelFormat); var px = new byte[bd.Stride * m.H];
            for (int y = 0; y < m.H; y++) for (int x = 0; x < m.W; x++)
                {
                    int o = (m.H - 1 - y) * bd.Stride + x * 3; bool a = m.Anda(x, y), w = m.Agua(x, y);
                    px[o] = (byte)(a ? (w ? 130 : 78) : 32); px[o + 1] = (byte)(a ? (w ? 100 : 96) : 27); px[o + 2] = (byte)(a ? (w ? 60 : 82) : 24);
                }
            System.Runtime.InteropServices.Marshal.Copy(px, 0, bd.Scan0, px.Length); fundo.UnlockBits(bd);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; var b = Bot;
            if (b == null || !b.NoMapa) { TextRenderer.DrawText(g, "O mapa aparece aqui quando o personagem entrar no jogo.", Font, ClientRectangle, Color.Silver, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak); return; }
            Pt eu; List<Pt> cam; List<Ser> seres; List<Chao> itens; uint alvo; string n;
            lock (b.Trava) { n = b.NomeMapa; eu = b.Eu; cam = b.CaminhoAtual.ToList(); seres = b.Seres.Values.ToList(); itens = b.Itens.Values.ToList(); alvo = b.Alvo; }
            if (n != nome) Fundo(n); if (fundo == null) return;
            // mostra um recorte em volta do personagem
            float z = 6; int cw = (int)(Width / z), ch = (int)(Height / z);
            float x0 = eu.X - cw / 2f, y0 = fundo.Height - 1 - eu.Y - ch / 2f;
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor; g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
            g.DrawImage(fundo, new RectangleF(-x0 * z, -y0 * z, fundo.Width * z, fundo.Height * z), new RectangleF(0, 0, fundo.Width, fundo.Height), GraphicsUnit.Pixel);
            Func<Pt, PointF> P = p => new PointF((p.X - x0 + .5f) * z, (fundo.Height - 1 - p.Y - y0 + .5f) * z);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            if (cam.Count > 1) using (var pen = new Pen(Color.FromArgb(150, 255, 255, 255), 1.5f)) g.DrawLines(pen, cam.Select(P).ToArray());
            foreach (var i in itens) Bola(g, Brushes.Gold, P(i.Pos), 3);
            foreach (var s in seres)
            {
                var p = P(s.Pos); Bola(g, s.Tipo == 5 ? Brushes.Tomato : s.Tipo == 0 ? Brushes.MediumPurple : Brushes.LightGreen, p, 5);
                if (s.Id == alvo) g.DrawEllipse(Pens.White, p.X - 8, p.Y - 8, 16, 16);
                TextRenderer.DrawText(g, s.Tipo == 5 ? Dados.Monstro(s.Job) : s.Nome, Font, new Point((int)p.X + 7, (int)p.Y - 8), Color.White);
            }
            Bola(g, Brushes.DeepSkyBlue, P(eu), 6);
            TextRenderer.DrawText(g, n + "  (" + eu + ")", Font, new Point(6, 5), Color.White, Color.FromArgb(24, 27, 32));
        }
        static void Bola(Graphics g, Brush b, PointF p, float r) { g.FillEllipse(b, p.X - r, p.Y - r, 2 * r, 2 * r); }
    }

    public class Tela : Form
    {
        public Bot Bot; Simulador sim; Config cfg = new Config { Monstros = new List<int> { 1002, 1007, 1063 } }; string pasta;
        TextBox host, user, senha, buscaMob, lootSo, lootNao, naoGuardar, npcMapa, mMon; NumericUpDown porta, slot, cura, curaHp, senta, levanta, peso, alcance, npcX, npcY, mNv, mSp, mHp, mInt, mMax, mPerto;
        ComboBox mapa, loot, mSkill, mAlvo; ListBox achados, escolhidos; CheckBox defender, roubar, guardar, lootAntes, atacar; DataGridView grade;
        Button ligar, parar, testar; Label estado, nums; ProgressBar bHp, bSp, bPeso, bExp; Label tHp, tSp, tPeso, tExp; PainelMapa pm; RichTextBox log; ComboBox filtro; ToolTip dica = new ToolTip();
        Queue<string[]> fila = new Queue<string[]>(); List<string[]> hist = new List<string[]>(); Timer rel = new Timer { Interval = 200 };

        public Tela(string p)
        {
            pasta = p; Text = "LightzBot - servidor particular"; Font = new Font("Segoe UI", 9); ClientSize = new Size(1180, 740); MinimumSize = new Size(1040, 680); StartPosition = FormStartPosition.CenterScreen; AutoScaleMode = AutoScaleMode.Dpi;
            var raiz = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Padding = new Padding(8) };
            raiz.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 510)); raiz.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); Controls.Add(raiz);
            var esq = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2 }; esq.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); esq.RowStyles.Add(new RowStyle(SizeType.Absolute, 84)); raiz.Controls.Add(esq, 0, 0);
            var abas = new TabControl { Dock = DockStyle.Fill }; esq.Controls.Add(abas, 0, 0);
            AbaCaca(Aba(abas, "Caça")); AbaLoot(Aba(abas, "Loot")); AbaMacros(Aba(abas, "Skills e macros")); AbaCura(Aba(abas, "Cura e armazém")); AbaCon(Aba(abas, "Conexão"));
            var bt = new FlowLayoutPanel { Dock = DockStyle.Fill }; esq.Controls.Add(bt, 0, 1);
            ligar = Bt(bt, "Iniciar", 110, (s, e) => Ligar(false)); parar = Bt(bt, "Parar", 80, (s, e) => Desligar()); testar = Bt(bt, "Testar no simulador", 150, (s, e) => Ligar(true));
            Bt(bt, "Salvar perfil", 105, (s, e) => Salva()); Bt(bt, "Abrir perfil", 105, (s, e) => Abre()); parar.Enabled = false;
            dica.SetToolTip(testar, "Roda o bot em um servidor de mentira, dentro deste programa.");

            var dir = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 4 }; raiz.Controls.Add(dir, 1, 0);
            dir.RowStyles.Add(new RowStyle(SizeType.Absolute, 132)); dir.RowStyles.Add(new RowStyle(SizeType.Percent, 55)); dir.RowStyles.Add(new RowStyle(SizeType.Absolute, 32)); dir.RowStyles.Add(new RowStyle(SizeType.Percent, 45));
            var st = new Panel { Dock = DockStyle.Fill }; dir.Controls.Add(st, 0, 0);
            estado = new Label { Location = new Point(2, 0), AutoSize = true, Font = new Font("Segoe UI Semibold", 12), Text = "Parado" }; st.Controls.Add(estado);
            Barra(st, "HP", 0, 30, out bHp, out tHp); Barra(st, "SP", 0, 54, out bSp, out tSp); Barra(st, "Peso", 310, 30, out bPeso, out tPeso); Barra(st, "Exp", 310, 54, out bExp, out tExp);
            nums = new Label { Location = new Point(2, 84), AutoSize = true }; st.Controls.Add(nums);
            pm = new PainelMapa { Dock = DockStyle.Fill }; dir.Controls.Add(pm, 0, 1);
            var lb = new FlowLayoutPanel { Dock = DockStyle.Fill, Margin = new Padding(0) }; dir.Controls.Add(lb, 0, 2);
            lb.Controls.Add(new Label { Text = "Mostrar no registro:", AutoSize = true, Margin = new Padding(3, 7, 0, 0) });
            filtro = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 120 }; filtro.Items.AddRange(new object[] { "Tudo", "Combate", "Loot", "Skill", "Mapa", "Armazém", "NPC", "Cura", "Exp", "Rede", "Sistema", "Erro" }); filtro.SelectedIndex = 0; filtro.SelectedIndexChanged += (s, e) => Refaz(); lb.Controls.Add(filtro);
            Bt(lb, "Limpar", 70, (s, e) => { hist.Clear(); log.Clear(); });
            log = new RichTextBox { Dock = DockStyle.Fill, ReadOnly = true, BackColor = Color.FromArgb(24, 27, 32), ForeColor = Color.Gainsboro, Font = new Font("Consolas", 9), BorderStyle = BorderStyle.None, HideSelection = false }; dir.Controls.Add(log, 0, 3);
            Poe(cfg); rel.Tick += (s, e) => Atualiza(); rel.Start(); FormClosing += (s, e) => { if (Bot != null) Bot.Parar(); if (sim != null) sim.Desligar(); };
            var ult = Path.Combine(pasta, "perfis", "ultimo.json"); if (File.Exists(ult)) try { Poe(Config.Abrir(ult)); } catch (Exception e) { Anota("Erro", "Não consegui ler o último perfil: " + e.Message); }
        }

        // ---- montagem ----
        static Panel Aba(TabControl t, string n) { var p = new TabPage(n) { UseVisualStyleBackColor = true, AutoScroll = true }; t.TabPages.Add(p); return p; }
        static Button Bt(Control p, string t, int w, EventHandler h) { var b = new Button { Text = t, Width = w, Height = 28 }; b.Click += h; p.Controls.Add(b); return b; }
        static T Em<T>(Control p, T c, int x, int y, int w) where T : Control { c.Location = new Point(x, y); if (w > 0) c.Width = w; p.Controls.Add(c); return c; }
        static void R(Control p, string t, int x, int y) { Em(p, new Label { Text = t, AutoSize = true }, x, y + 3, 0); }
        static NumericUpDown N(Control p, int x, int y, int w, decimal mi, decimal ma, int casas = 0) { return Em(p, new NumericUpDown { Minimum = mi, Maximum = ma, DecimalPlaces = casas, Increment = casas > 0 ? 0.5m : 1 }, x, y, w); }
        static CheckBox C(Control p, string t, int x, int y) { return Em(p, new CheckBox { Text = t, AutoSize = true }, x, y, 0); }
        void Barra(Control p, string n, int x, int y, out ProgressBar b, out Label t)
        {
            R(p, n, x, y - 3); b = Em(p, new ProgressBar { Height = 14 }, x + 40, y + 2, 140); t = Em(p, new Label { AutoSize = true, Text = "-" }, x + 185, y, 0);
        }
        void AbaCaca(Control p)
        {
            R(p, "Mapa", 10, 12); mapa = Em(p, new ComboBox { AutoCompleteMode = AutoCompleteMode.SuggestAppend, AutoCompleteSource = AutoCompleteSource.ListItems }, 70, 12, 400);
            mapa.BeginUpdate(); foreach (var m in Dados.Mapas) mapa.Items.Add(m.Key + (m.Value == "" ? "" : " - " + m.Value)); mapa.EndUpdate();
            R(p, "Procurar monstro", 10, 48); buscaMob = Em(p, new TextBox(), 120, 48, 120); buscaMob.TextChanged += (s, e) => Busca();
            R(p, "Monstros para caçar", 270, 48);
            achados = Em(p, new ListBox { Height = 300, SelectionMode = SelectionMode.MultiExtended }, 10, 78, 210); escolhidos = Em(p, new ListBox { Height = 300, SelectionMode = SelectionMode.MultiExtended }, 270, 78, 200);
            EventHandler por = (s, e) => { foreach (Opcao o in achados.SelectedItems.Cast<Opcao>().ToList()) if (!escolhidos.Items.Cast<Opcao>().Any(x => x.Id == o.Id)) escolhidos.Items.Add(o); };
            EventHandler tir = (s, e) => { foreach (var o in escolhidos.SelectedItems.Cast<object>().ToList()) escolhidos.Items.Remove(o); };
            Em(p, new Button { Text = ">", Height = 30 }, 228, 180, 34).Click += por; Em(p, new Button { Text = "<", Height = 30 }, 228, 216, 34).Click += tir; achados.DoubleClick += por; escolhidos.DoubleClick += tir;
            defender = C(p, "Revidar qualquer monstro que atacar o personagem", 10, 392); roubar = C(p, "Não atacar monstro que já está com outro jogador", 10, 418);
            atacar = C(p, "Usar ataque normal", 10, 444); R(p, "Alcance (0 = automático)", 200, 442); alcance = N(p, 350, 442, 50, 0, 14); Busca();
        }
        void AbaLoot(Control p)
        {
            R(p, "Forma de loot", 10, 12); loot = Em(p, new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList }, 110, 12, 260); loot.Items.AddRange(new object[] { "Pegar tudo", "Pegar só os itens da lista", "Não pegar nada" });
            lootAntes = C(p, "Pegar os itens antes de atacar o próximo monstro", 10, 46);
            lootSo = Lista(p, "Pegar só estes itens (vale para a opção \"só os itens da lista\")", 78); lootNao = Lista(p, "Nunca pegar estes itens", 218);
            Em(p, new Label { Text = "O bot só pega itens que caíram dos monstros que ele matou.", AutoSize = true, ForeColor = Color.DimGray }, 10, 360, 0);
        }
        TextBox Lista(Control p, string t, int y)
        {
            R(p, t, 10, y); var cb = Em(p, new ComboBox { AutoCompleteMode = AutoCompleteMode.SuggestAppend, AutoCompleteSource = AutoCompleteSource.ListItems }, 10, y + 26, 350);
            cb.BeginUpdate(); cb.Items.AddRange(Dados.Itens.OrderBy(i => i.Value).Select(i => (object)new Opcao { Id = i.Key, Txt = i.Value + " (" + i.Key + ")" }).ToArray()); cb.EndUpdate();
            var tb = Em(p, new TextBox { Multiline = true, Height = 50 }, 10, y + 58, 460); dica.SetToolTip(tb, "Números dos itens, separados por vírgula");
            Em(p, new Button { Text = "Adicionar", Height = 25 }, 370, y + 25, 100).Click += (s, e) => { var o = cb.SelectedItem as Opcao; if (o != null && !Config.Ids(tb.Text).Contains(o.Id)) tb.Text = (tb.Text.Trim() == "" ? "" : tb.Text.Trim().TrimEnd(',') + ", ") + o.Id; }; return tb;
        }
        void AbaMacros(Control p)
        {
            R(p, "Skill", 10, 10); mSkill = Em(p, new ComboBox { AutoCompleteMode = AutoCompleteMode.SuggestAppend, AutoCompleteSource = AutoCompleteSource.ListItems }, 60, 10, 280);
            mSkill.BeginUpdate(); mSkill.Items.AddRange(Dados.Skills.OrderBy(i => i.Value).Select(i => (object)new Opcao { Id = i.Key, Txt = i.Value + " (" + i.Key + ")" }).ToArray()); mSkill.EndUpdate();
            R(p, "Nível", 350, 10); mNv = N(p, 415, 10, 55, 1, 20);
            R(p, "Usar em", 10, 40); mAlvo = Em(p, new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList }, 60, 40, 130); mAlvo.Items.AddRange(new object[] { "Monstro", "Eu", "Chao" }); mAlvo.SelectedIndex = 0;
            R(p, "Só no monstro", 200, 40); mMon = Em(p, new TextBox(), 290, 40, 180); dica.SetToolTip(mMon, "Nome ou número. Vazio = qualquer monstro da caça.");
            R(p, "SP acima de %", 10, 72); mSp = N(p, 110, 72, 50, 0, 100); R(p, "HP até %", 175, 72); mHp = N(p, 235, 72, 50, 1, 100); R(p, "Intervalo (segundos)", 300, 72); mInt = N(p, 420, 72, 50, 0.5m, 3600, 1);
            R(p, "Usos por monstro (0 = sem limite)", 10, 102); mMax = N(p, 215, 102, 50, 0, 99); R(p, "Monstros perto, mínimo", 280, 102); mPerto = N(p, 420, 102, 50, 0, 50); mSp.Value = 10; mHp.Value = 100; mInt.Value = 2;
            Em(p, new Button { Text = "Adicionar macro", Height = 28 }, 10, 134, 130).Click += (s, e) =>
            {
                var o = mSkill.SelectedItem as Opcao; if (o == null) { MessageBox.Show(this, "Escolha uma skill da lista."); return; }
                Linha(new Macro { SkillId = o.Id, Nivel = (int)mNv.Value, Alvo = mAlvo.Text, Monstro = mMon.Text, SpMin = (int)mSp.Value, HpMax = (int)mHp.Value, Intervalo = (double)mInt.Value, MaxPorMonstro = (int)mMax.Value, Perto = (int)mPerto.Value });
            };
            Em(p, new Button { Text = "Remover", Height = 28 }, 146, 134, 85).Click += (s, e) => { foreach (DataGridViewRow r in grade.SelectedRows) grade.Rows.Remove(r); };
            Em(p, new Button { Text = "Subir", Height = 28 }, 237, 134, 70).Click += (s, e) => { if (grade.CurrentRow == null || grade.CurrentRow.Index == 0) return; var r = grade.CurrentRow; int i = r.Index; grade.Rows.Remove(r); grade.Rows.Insert(i - 1, r); grade.ClearSelection(); r.Selected = true; grade.CurrentCell = r.Cells[0]; };
            grade = Em(p, new DataGridView { Height = 300, AllowUserToAddRows = false, RowHeadersVisible = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect, BackgroundColor = SystemColors.Window, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, AllowUserToResizeRows = false }, 10, 170, 470);
            grade.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "On", FillWeight = 28 });
            foreach (var c in new[] { "Skill:120", "Nv:28", "Em:58", "Monstro:62", "SP>:34", "HP≤:36", "Seg:36", "Usos:38", "Perto:40" }) { var q = c.Split(':'); grade.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = q[0], FillWeight = int.Parse(q[1]), ReadOnly = true, SortMode = DataGridViewColumnSortMode.NotSortable }); }
            Em(p, new Label { Text = "A ordem vale: o bot usa a primeira macro que puder.", AutoSize = true, ForeColor = Color.DimGray }, 10, 476, 0);
        }
        void Linha(Macro m)
        {
            int i = grade.Rows.Add(m.Ativo, Dados.Skill(m.SkillId), m.Nivel, m.Alvo == "Chao" ? "Chão" : m.Alvo, m.Monstro == "" ? "Todos" : m.Monstro, m.SpMin, m.HpMax, m.Intervalo, m.MaxPorMonstro, m.Perto); grade.Rows[i].Tag = m;
        }
        void AbaCura(Control p)
        {
            R(p, "Item de cura (número, 0 = nenhum)", 10, 12); cura = N(p, 260, 12, 80, 0, 9999999); R(p, "Usar com HP abaixo de %", 10, 42); curaHp = N(p, 260, 42, 80, 0, 100);
            R(p, "Sentar com HP abaixo de %", 10, 72); senta = N(p, 260, 72, 80, 0, 100); R(p, "Levantar com HP em %", 10, 102); levanta = N(p, 260, 102, 80, 1, 100);
            guardar = C(p, "Guardar os itens no armazém", 10, 150); R(p, "Quando o peso chegar a %", 10, 178); peso = N(p, 260, 178, 80, 10, 100);
            R(p, "NPC do armazém: mapa, X e Y", 10, 208); npcMapa = Em(p, new TextBox(), 260, 208, 80); npcX = N(p, 346, 208, 55, 0, 999); npcY = N(p, 406, 208, 55, 0, 999);
            R(p, "Não guardar estes itens (números)", 10, 238); naoGuardar = Em(p, new TextBox(), 260, 238, 200);
        }
        void AbaCon(Control p)
        {
            R(p, "Endereço", 10, 12); host = Em(p, new TextBox(), 120, 12, 200); R(p, "Porta", 335, 12); porta = N(p, 380, 12, 70, 1, 65535);
            R(p, "Usuário", 10, 44); user = Em(p, new TextBox(), 120, 44, 200); R(p, "Senha", 10, 76); senha = Em(p, new TextBox { UseSystemPasswordChar = true }, 120, 76, 200); R(p, "Slot (0 a 14)", 10, 108); slot = N(p, 120, 108, 60, 0, 14);
            Em(p, new Label { Size = new Size(450, 90), ForeColor = Color.DimGray, Text = "Funciona com servidor particular rAthena na versão 20211103, neste PC ou na rede local. Não funciona no LATAM.\r\n\r\nA senha não é salva: digite de novo cada vez que abrir o programa." }, 10, 150, 450);
        }
        void Busca()
        {
            var t = buscaMob.Text.Trim(); achados.BeginUpdate(); achados.Items.Clear();
            foreach (var m in Dados.Monstros.Where(m => t == "" || m.Value.IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0 || m.Key.ToString() == t)) achados.Items.Add(new Opcao { Id = m.Key, Txt = m.Value + " (" + m.Key + ")" }); achados.EndUpdate();
        }

        // ---- perfil ----
        static decimal Lim(NumericUpDown n, decimal v) { return Math.Max(n.Minimum, Math.Min(n.Maximum, v)); }
        public void Poe(Config c)
        {
            cfg = c; host.Text = c.Host; porta.Value = Lim(porta, c.Porta); user.Text = c.Usuario; slot.Value = Lim(slot, c.Slot); int i = Dados.Mapas.Keys.ToList().IndexOf(c.Mapa); mapa.SelectedIndex = i;
            escolhidos.Items.Clear(); foreach (var m in c.Monstros) escolhidos.Items.Add(new Opcao { Id = m, Txt = Dados.Monstro(m) + " (" + m + ")" });
            defender.Checked = c.Defender; roubar.Checked = c.NaoRoubar; atacar.Checked = c.UsarAtaque; alcance.Value = Lim(alcance, c.Alcance);
            loot.SelectedIndex = c.Loot == "Lista" ? 1 : c.Loot == "Nada" ? 2 : 0; lootSo.Text = c.LootItens; lootNao.Text = c.LootIgnorar; lootAntes.Checked = c.LootAntes;
            cura.Value = Lim(cura, c.CuraItem); curaHp.Value = Lim(curaHp, c.CuraHp); senta.Value = Lim(senta, c.SentarHp); levanta.Value = Lim(levanta, c.LevantarHp); guardar.Checked = c.Guardar; peso.Value = Lim(peso, c.PesoGuardar);
            npcMapa.Text = c.NpcMapa; npcX.Value = Lim(npcX, c.NpcX); npcY.Value = Lim(npcY, c.NpcY); naoGuardar.Text = c.NaoGuardar; grade.Rows.Clear(); foreach (var m in c.Macros) Linha(m);
        }
        public Config Le()
        {
            var c = new Config { Host = host.Text.Trim(), Porta = (int)porta.Value, Usuario = user.Text.Trim(), Slot = (int)slot.Value, Mapa = mapa.Text.Split(' ')[0].Trim(), Defender = defender.Checked, NaoRoubar = roubar.Checked, UsarAtaque = atacar.Checked, Alcance = (int)alcance.Value,
                Loot = new[] { "Tudo", "Lista", "Nada" }[Math.Max(0, loot.SelectedIndex)], LootItens = lootSo.Text, LootIgnorar = lootNao.Text, LootAntes = lootAntes.Checked, CuraItem = (int)cura.Value, CuraHp = (int)curaHp.Value, SentarHp = (int)senta.Value, LevantarHp = (int)levanta.Value,
                Guardar = guardar.Checked, PesoGuardar = (int)peso.Value, NpcMapa = npcMapa.Text.Trim(), NpcX = (int)npcX.Value, NpcY = (int)npcY.Value, NaoGuardar = naoGuardar.Text };
            c.Monstros = escolhidos.Items.Cast<Opcao>().Select(o => o.Id).ToList(); grade.EndEdit();
            foreach (DataGridViewRow r in grade.Rows) { var m = (Macro)r.Tag; m.Ativo = (bool)r.Cells[0].Value; c.Macros.Add(m); }
            return c;
        }
        void Salva() { using (var d = new SaveFileDialog { Filter = "Perfil|*.json", InitialDirectory = PastaPerfis(), FileName = "perfil.json" }) if (d.ShowDialog(this) == DialogResult.OK) Le().Salvar(d.FileName); }
        void Abre() { using (var d = new OpenFileDialog { Filter = "Perfil|*.json", InitialDirectory = PastaPerfis() }) if (d.ShowDialog(this) == DialogResult.OK) try { Poe(Config.Abrir(d.FileName)); } catch (Exception e) { MessageBox.Show(this, "Não consegui abrir o perfil: " + e.Message); } }
        string PastaPerfis() { var p = Path.Combine(pasta, "perfis"); Directory.CreateDirectory(p); return p; }

        // ---- execucao ----
        public void Ligar(bool simulado)
        {
            var c = Le(); string erro = Dados.AbrirMapa(c.Mapa) == null ? "Escolha um mapa da lista." : c.Monstros.Count == 0 ? "Escolha pelo menos um monstro para caçar." : !simulado && (c.Usuario == "" || senha.Text == "") ? "Preencha usuário e senha na aba Conexão." : null;
            if (erro != null) { MessageBox.Show(this, erro); return; }
            try { c.Salvar(Path.Combine(pasta, "perfis", "ultimo.json")); } catch (Exception e) { Anota("Erro", "Não consegui salvar o perfil: " + e.Message); }
            Desligar(); var s = senha.Text;
            if (simulado)
            {
                sim = new Simulador { MapaIni = c.Mapa, PosIni = new Pt(60, 190) }; sim.Povoar(c.Mapa, c.Monstros, 60); sim.Ligar();
                c.Host = "127.0.0.1"; c.Porta = sim.Porta; c.Slot = 0; s = "teste"; Anota("Sistema", "SIMULAÇÃO: servidor de mentira, só para testar. No simulador só existem Golpe Fulminante, Lanças de Fogo e Curar (skills 5, 19 e 28).");
            }
            Text = simulado ? "LightzBot - SIMULAÇÃO" : "LightzBot - servidor particular"; Bot = new Bot(c, s); Bot.Log += (a, b) => { lock (fila) fila.Enqueue(new[] { DateTime.Now.ToString("HH:mm:ss"), a, b }); };
            pm.Bot = Bot; Bot.Iniciar(); ligar.Enabled = testar.Enabled = false; parar.Enabled = true;
        }
        public void Desligar() { if (Bot != null) Bot.Parar(); if (sim != null) { sim.Desligar(); sim = null; } ligar.Enabled = testar.Enabled = true; parar.Enabled = false; }
        void Anota(string a, string b) { lock (fila) fila.Enqueue(new[] { DateTime.Now.ToString("HH:mm:ss"), a, b }); }
        static Color Cor(string c) { return c == "Erro" ? Color.Salmon : c == "Loot" ? Color.Gold : c == "Skill" ? Color.LightSkyBlue : c == "Exp" ? Color.PaleGreen : c == "Armazém" || c == "NPC" ? Color.Plum : c == "Cura" ? Color.LightPink : c == "Combate" ? Color.Gainsboro : Color.DarkGray; }
        void Escreve(string[] l) { if (filtro.SelectedIndex > 0 && filtro.Text != l[1]) return; log.SelectionStart = log.TextLength; log.SelectionColor = Cor(l[1]); log.AppendText(l[0] + "  " + l[1].PadRight(8) + " " + l[2] + "\n"); }
        void Refaz() { log.Clear(); foreach (var l in hist) Escreve(l); log.ScrollToCaret(); }
        static void Enche(ProgressBar b, Label t, long v, long m) { int p = m <= 0 ? 0 : (int)Math.Max(0, Math.Min(100, 100 * v / m)); b.Value = p; t.Text = v + "/" + m; }
        public void Atualiza()
        {
            string[][] n; lock (fila) { n = fila.ToArray(); fila.Clear(); }
            if (n.Length > 0)
            {
                hist.AddRange(n); if (hist.Count > 1500) { hist.RemoveRange(0, 500); Refaz(); } else { foreach (var l in n) Escreve(l); log.ScrollToCaret(); }
                try { var p = Path.Combine(pasta, "logs"); Directory.CreateDirectory(p); File.AppendAllLines(Path.Combine(p, DateTime.Now.ToString("yyyy-MM-dd") + ".txt"), n.Select(l => string.Join("  ", l)), Encoding.UTF8); } catch (IOException) { }
            }
            var b = Bot; if (b == null) return;
            lock (b.Trava)
            {
                estado.Text = (b.Nome == "" ? "" : b.Nome + " - nível " + b.Nivel + " - ") + b.Estado; Enche(bHp, tHp, b.Hp, b.HpMax); Enche(bSp, tSp, b.Sp, b.SpMax); Enche(bPeso, tPeso, b.Peso / 10, b.PesoMax / 10); Enche(bExp, tExp, b.Exp, b.ExpProx);
                var t = DateTime.UtcNow - b.Inicio; nums.Text = string.Format("Monstros mortos: {0}    Itens pegos: {1}    Itens guardados: {2}    Skills usadas: {3}\r\nPassos: {4}    Mortes: {5}    Zeny: {6}{7}", b.Mortos, b.Pegos, b.Guardados, b.SkillsUsadas, b.Passos, b.Mortes, b.Zeny, b.Estado == "Parado" ? "" : "    Tempo: " + t.ToString(@"hh\:mm\:ss"));
                if (b.Estado == "Parado" && parar.Enabled) { ligar.Enabled = testar.Enabled = true; parar.Enabled = false; }
            }
            pm.Invalidate();
        }
        public void Foto(string arq, int aba) { ((TabControl)((TableLayoutPanel)((TableLayoutPanel)Controls[0]).Controls[0]).Controls[0]).SelectedIndex = aba; Application.DoEvents(); using (var b = new Bitmap(Width, Height)) { TopMost = true; Refresh(); Application.DoEvents(); using (var g = Graphics.FromImage(b)) g.CopyFromScreen(Location, Point.Empty, Size); b.Save(arq, ImageFormat.Png); } }
    }

    static class Program
    {
        [STAThread]
        static int Main(string[] a)
        {
            var pasta = AppDomain.CurrentDomain.BaseDirectory;
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            try { Dados.Carregar(Path.Combine(pasta, "dados")); } catch (Exception e) { if (a.Length == 0) MessageBox.Show("Não consegui ler a pasta dados: " + e.Message); else File.WriteAllText(a[1], e.ToString()); return 2; }
            if (a.Length > 1 && a[0] == "--teste") return Teste.Rodar(a[1]);
            var t = new Tela(pasta);
            if (a.Length > 1 && a[0] == "--foto")
            {
                var c = new Config { Monstros = new List<int> { 1002, 1007, 1063 } }; c.Macros.Add(new Macro { SkillId = 5, Nivel = 5 }); c.Macros.Add(new Macro { SkillId = 28, Nivel = 3, Alvo = "Eu", HpMax = 60, Intervalo = 5 });
                t.Poe(c); t.Show(); t.Ligar(true); var fim = DateTime.UtcNow.AddSeconds(14); while (DateTime.UtcNow < fim) { Application.DoEvents(); System.Threading.Thread.Sleep(15); }
                for (int i = 0; i < 5; i++) t.Foto(Path.Combine(a[1], "tela" + i + ".png"), i); t.Close(); return 0;
            }
            Application.Run(t); return 0;
        }
    }
}
