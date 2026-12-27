// LightzBot - conexao e decisoes do personagem
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace LightzBot
{
    public class Ser
    {
        public uint Id; public int Tipo, Job, Vel = 200; public string Nome = ""; public Pt De, Para; public DateTime Ini; public double Dur;
        public int Hp = -1, HpMax = -1; public uint AlvoOutro; public DateTime TocadoOutro, MeBateu;
        public Pt Pos
        {
            get
            {
                if (Dur <= 0) return Para;
                double f = Math.Min(1, (DateTime.UtcNow - Ini).TotalSeconds / Dur);
                return new Pt((int)Math.Round(De.X + (Para.X - De.X) * f), (int)Math.Round(De.Y + (Para.Y - De.Y) * f));
            }
        }
        public void Fixa(Pt p) { De = Para = p; Dur = 0; }
        public void Move(Pt a, Pt b) { De = a; Para = b; Ini = DateTime.UtcNow; Dur = a.Dist(b) * Vel / 1000.0; }
    }
    public class Chao { public uint Id; public int Item, Qtd; public Pt Pos; public DateTime Visto; public int Tent; public DateTime Ignora; }
    public class Inv { public int Idx, Item, Qtd; public bool Vestido; }
    class Pers { public int Slot; public string Nome; public int Nivel; }

    public class Bot
    {
        public readonly object Trava = new object();
        public Config Cfg; string senha;
        public event Action<string, string> Log;

        // estado visivel
        public string Estado = "Parado", Nome = "", NomeMapa = "";
        public int Hp, HpMax, Sp, SpMax, Nivel, NivelJob, Peso, PesoMax, Alcance = 1;
        public long Exp, ExpProx, ExpJob, ExpJobProx, Zeny;
        public int Mortos, Pegos, Mortes, Guardados, SkillsUsadas, Passos;
        public bool NoMapa, Sentado, Morto;
        public DateTime Inicio;
        public Dictionary<uint, Ser> Seres = new Dictionary<uint, Ser>();
        public Dictionary<uint, Chao> Itens = new Dictionary<uint, Chao>();
        public Dictionary<int, Inv> Inventario = new Dictionary<int, Inv>();
        public Dictionary<int, int[]> MinhasSkills = new Dictionary<int, int[]>(); // id -> nivel, alcance
        public List<Pt> CaminhoAtual = new List<Pt>();
        public uint Alvo;

        TcpClient tcp; Thread tRec, tDec; volatile bool rodando; int geracao;
        uint aid, id1, id2, cid; byte sexo; int brutos; string fase = "";
        List<Pers> pers = new List<Pers>(); bool escolheu, pediuLista;
        List<Pt> andando = new List<Pt>(); Pt andaDe, fixo; DateTime andaIni; int vel = 150;
        DateTime tAnda, tAtaque, tPocao, tTick, tAcao, tAlvo, tSkill, castFim, tMorte, tNpc, tAgredido, tGuardaPausa;
        Dictionary<uint, DateTime> ignorar = new Dictionary<uint, DateTime>();
        Dictionary<Macro, DateTime> usoMacro = new Dictionary<Macro, DateTime>();
        Dictionary<Macro, int> usoNoAlvo = new Dictionary<Macro, int>();
        List<Pt> ondeMatei = new List<Pt>(); Pt? passeio; bool guardando, armazemAberto; int npcTent; DateTime tDano; uint npcFalando;
        Random rnd = new Random();

        public Bot(Config c, string s) { Cfg = c; senha = s; }
        void L(string cat, string t) { var h = Log; if (h != null) h(cat, t); }
        static double Seg(DateTime t) { return (DateTime.UtcNow - t).TotalSeconds; }

        public void Iniciar()
        {
            rodando = true; Inicio = DateTime.UtcNow;
            tDec = new Thread(LoopDecide) { IsBackground = true }; tDec.Start();
            Entrar();
        }
        void Entrar() { fase = "login"; Estado = "Conectando"; Conecta(Cfg.Host, Cfg.Porta); }
        public void Parar()
        {
            rodando = false; Fecha(); lock (Trava) { NoMapa = false; Estado = "Parado"; }
            L("Sistema", "Bot parado.");
        }
        void Fecha() { geracao++; try { if (tcp != null) tcp.Close(); } catch { } }

        void Conecta(string host, int porta)
        {
            Fecha(); int g = geracao; string f = fase;
            tRec = new Thread(() =>
            {
                string erro = "O servidor fechou a conexão.";
                try
                {
                    var ip = Rede.Resolver(host); L("Rede", "Conectando em " + ip + ":" + porta + " (" + f + ")...");
                    var t = new TcpClient(); t.NoDelay = true; t.Connect(ip, porta);
                    lock (Trava) { if (g != geracao) { t.Close(); return; } tcp = t; }
                    brutos = f == "char" ? 4 : 0;
                    if (f == "login") Envia(new Msg(0x64).I(20211103).T(Cfg.Usuario, 24).T(senha, 24).B(0));
                    else if (f == "char") Envia(new Msg(0x65).I(aid).I(id1).I(id2).S(0).B(sexo));
                    else Envia(new Msg(0x436).I(aid).I(cid).I(id1).I(Environment.TickCount).I(0).B(sexo));
                    var le = new Leitor(); var b = new byte[16384]; var st = t.GetStream(); int n;
                    while ((n = st.Read(b, 0, b.Length)) > 0)
                    {
                        le.Por(b, n);
                        if (brutos > 0) { if (le.Bruto(brutos) == null) continue; brutos = 0; }
                        byte[] m;
                        while (g == geracao && (m = le.Proxima(Tam)) != null) lock (Trava) { if (g == geracao) Trata(m); }
                        if (g != geracao) return;
                    }
                }
                catch (Exception e) { erro = e.Message; }
                if (g != geracao || !rodando) return;
                L("Erro", erro);
                lock (Trava) { NoMapa = false; Estado = "Desconectado"; }
                bool fatal; lock (Trava) fatal = parou;
                if (fatal || erro.Contains("rede local")) { rodando = false; Estado = "Parado"; return; }
                L("Rede", "Nova tentativa em 10 segundos.");
                for (int i = 0; i < 100 && rodando && g == geracao; i++) Thread.Sleep(100);
                if (rodando && g == geracao) Entrar();
            }) { IsBackground = true };
            tRec.Start();
        }
        bool parou;
        static int Tam(int id) { int n; return Dados.Tamanhos.TryGetValue(id, out n) ? n : 0; }
        void Envia(Msg m)
        {
            var b = m.Fim();
            try { var t = tcp; if (t != null) lock (t) t.GetStream().Write(b, 0, b.Length); }
            catch (Exception) { }
        }

        // ---------- posicao ----------
        public Pt Eu
        {
            get
            {
                if (andando.Count == 0) return fixo;
                double ms = (DateTime.UtcNow - andaIni).TotalMilliseconds; Pt a = andaDe;
                foreach (var p in andando) { ms -= (p.X != a.X && p.Y != a.Y) ? vel * 1.4 : vel; if (ms < 0) return a; a = p; }
                return a;
            }
        }
        bool Parado { get { return andando.Count == 0 || Eu.Dist(andando[andando.Count - 1]) == 0; } }

        // ---------- mensagens recebidas ----------
        void Trata(byte[] d)
        {
            int id = Msg.U16(d, 0); Ser s; Inv v; Pt a, b;
            switch (id)
            {
                case 0x0AC4:
                    id1 = Msg.U32(d, 4); aid = Msg.U32(d, 8); id2 = Msg.U32(d, 12); sexo = d[46];
                    if (d.Length < 64 + 160) { parou = true; L("Erro", "Login aceito, mas não há servidor de personagens ligado."); return; }
                    L("Rede", "Login aceito. Servidor: " + Msg.Txt(d, 70, 20));
                    fase = "char"; pers.Clear(); escolheu = pediuLista = false;
                    Conecta(new IPAddress(Msg.U32(d, 64)).ToString(), Msg.U16(d, 68)); return;
                case 0x083E: case 0x006A: case 0x0B02:
                    parou = true; L("Erro", "Login recusado (código " + (id == 0x6A ? d[2] : (int)Msg.U32(d, 2)) + "). Confira usuário e senha."); Fecha(); rodando = false; Estado = "Parado"; return;
                case 0x006C: parou = true; L("Erro", "O servidor de personagens recusou a entrada (código " + d[2] + ")."); return;
                case 0x0081: L("Erro", "O servidor desconectou o personagem (código " + d[2] + ")."); return;
                case 0x006B: LePers(d, 27); return;
                case 0x099D: case 0x0B72: LePers(d, 4); Escolhe(); return;
                case 0x09A0: if (!pediuLista) { pediuLista = true; Envia(new Msg(0x9A1)); } return;
                case 0x08B9:
                    if (d[10] != 0) { parou = true; L("Erro", "O servidor pede PIN. No servidor particular, deixe pincode_enabled: no em conf/char_athena.conf."); }
                    return;
                case 0x0AC5:
                    cid = Msg.U32(d, 2); NomeMapa = Limpa(Msg.Txt(d, 6, 16)); fase = "mapa";
                    Conecta(new IPAddress(Msg.U32(d, 22)).ToString(), Msg.U16(d, 26)); return;
                case 0x0283: return;
                case 0x02EB:
                    ZeraMapa(); Fixo(Msg.Pos(d, 6)); Entrou(); return;
                case 0x0091:
                    NomeMapa = Limpa(Msg.Txt(d, 2, 16)); ZeraMapa(); Fixo(new Pt(Msg.U16(d, 18), Msg.U16(d, 20))); Entrou(); return;
                case 0x0AC7: case 0x0092:
                    NoMapa = false; NomeMapa = Limpa(Msg.Txt(d, 2, 16)); fase = "mapa";
                    Conecta(new IPAddress(Msg.U32(d, 22)).ToString(), Msg.U16(d, 26)); return;
                case 0x0087:
                    Msg.Mov(d, 6, out a, out b); var mp = Dados.AbrirMapa(NomeMapa);
                    var cam = mp == null ? null : mp.Caminho(a, b, 0);
                    andaDe = a; andando = cam ?? new List<Pt> { b }; andaIni = DateTime.UtcNow; fixo = b; Passos += andando.Count; return;
                case 0x0088:
                    a = new Pt(Msg.U16(d, 6), Msg.U16(d, 8));
                    if (Msg.U32(d, 2) == aid) Fixo(a); else if (Seres.TryGetValue(Msg.U32(d, 2), out s)) s.Fixa(a); return;
                case 0x09FF: Unidade(d, 0, 63, 73, 84); return;
                case 0x09FE: Unidade(d, 0, 63, 72, 83); return;
                case 0x09FD: Unidade(d, 1, 67, 79, 90); return;
                case 0x0086:
                    if (Seres.TryGetValue(Msg.U32(d, 2), out s)) { Msg.Mov(d, 6, out a, out b); s.Move(a, b); } return;
                case 0x0080: Sumiu(Msg.U32(d, 2), d[6]); return;
                case 0x0977: if (Seres.TryGetValue(Msg.U32(d, 2), out s)) { s.Hp = Msg.I32(d, 6); s.HpMax = Msg.I32(d, 10); } return;
                case 0x08C8:
                    if (d[29] == 1) return; // 1 = animacao de pegar item
                    Dano(Msg.U32(d, 2), Msg.U32(d, 6), Msg.I32(d, 22) + Msg.I32(d, 30), 0, d[29]); return;
                case 0x01DE: Dano(Msg.U32(d, 4), Msg.U32(d, 8), Msg.I32(d, 24), Msg.U16(d, 2), 0); return;
                case 0x0B1A: case 0x07FB: case 0x013E:
                    if (Msg.U32(d, 2) == aid) castFim = DateTime.UtcNow.AddMilliseconds(Math.Min(15000, (double)Msg.U32(d, 20))); return;
                case 0x0110:
                    castFim = DateTime.MinValue; L("Skill", "Falhou: " + Dados.Skill(Msg.U16(d, 2)) + "."); return;
                case 0x0ADD:
                    Itens[Msg.U32(d, 2)] = new Chao { Id = Msg.U32(d, 2), Item = Msg.I32(d, 6), Pos = new Pt(Msg.U16(d, 13), Msg.U16(d, 15)), Qtd = Msg.U16(d, 19), Visto = DateTime.UtcNow }; return;
                case 0x009D: return;
                case 0x00A1: Itens.Remove(Msg.U32(d, 2)); return;
                case 0x0B41:
                    if (d[33] == 0)
                    {
                        int ix = Msg.U16(d, 2), q = Msg.U16(d, 4), it = Msg.I32(d, 6);
                        if (Inventario.TryGetValue(ix, out v)) v.Qtd += q; else Inventario[ix] = new Inv { Idx = ix, Item = it, Qtd = q };
                        if (NoMapa && !armazemAberto) { Pegos += q; L("Loot", "Pegou " + q + "x " + Dados.Item(it)); }
                    }
                    else L("Loot", "Não conseguiu pegar o item (código " + d[33] + ").");
                    return;
                case 0x00AF: Tira(Msg.U16(d, 2), Msg.U16(d, 4)); return;
                case 0x07FA: Tira(Msg.U16(d, 4), Msg.U16(d, 6)); return;
                case 0x01C8:
                    if (Msg.U32(d, 8) == aid && Inventario.TryGetValue(Msg.U16(d, 2), out v)) { v.Qtd = Msg.U16(d, 12); if (v.Qtd <= 0) Inventario.Remove(v.Idx); } return;
                case 0x0B08: if (d[4] == 0) Inventario.Clear(); else if (d[4] == 2) Abriu(); return;
                case 0x0B09:
                    if (d[4] == 0) for (int o = 5; o + 34 <= d.Length; o += 34) Inventario[Msg.U16(d, o)] = new Inv { Idx = Msg.U16(d, o), Item = Msg.I32(d, o + 2), Qtd = Msg.U16(d, o + 7), Vestido = Msg.U32(d, o + 9) != 0 };
                    return;
                case 0x0B39:
                    if (d[4] == 0) for (int o = 5; o + 68 <= d.Length; o += 68) Inventario[Msg.U16(d, o)] = new Inv { Idx = Msg.U16(d, o), Item = Msg.I32(d, o + 2), Qtd = 1, Vestido = Msg.U32(d, o + 11) != 0 };
                    return;
                case 0x00F2: Abriu(); return;
                case 0x00F8: armazemAberto = false; return;
                case 0x00B0: Param(Msg.U16(d, 2), Msg.I32(d, 4)); return;
                case 0x00B1: Param(Msg.U16(d, 2), Msg.I32(d, 4)); return;
                case 0x0ACB: Param(Msg.U16(d, 2), Msg.I64(d, 4)); return;
                case 0x013A: Alcance = Math.Max(1, Msg.U16(d, 2)); return;
                case 0x0B32:
                    MinhasSkills.Clear();
                    for (int o = 4; o + 15 <= d.Length; o += 15) if (Msg.U16(d, o + 6) > 0) MinhasSkills[Msg.U16(d, o)] = new[] { Msg.U16(d, o + 6), Msg.I16(d, o + 10) };
                    return;
                case 0x00B4: L("NPC", System.Text.RegularExpressions.Regex.Replace(Msg.Txt(d, 8, d.Length - 8), @"\^[0-9a-fA-F]{6}", "")); return;
                case 0x00B5: npcFalando = Msg.U32(d, 2); tNpc = DateTime.UtcNow; Envia(new Msg(0xB9).I(npcFalando)); return;
                case 0x00B7: Menu(d); return;
                case 0x00B6: Envia(new Msg(0x146).I(Msg.U32(d, 2))); npcFalando = 0; return;
            }
        }
        static string Limpa(string m) { int i = m.IndexOf('.'); return i < 0 ? m : m.Substring(0, i); }
        void Fixo(Pt p) { fixo = p; andando = new List<Pt>(); }
        void ZeraMapa()
        {
            Seres.Clear(); Itens.Clear(); ignorar.Clear(); ondeMatei.Clear(); CaminhoAtual.Clear(); Alvo = 0; passeio = foraPortal = null; armazemAberto = false; npcFalando = 0;
            tAnda = tAcao = DateTime.MinValue; castFim = DateTime.MinValue;
        }
        void Entrou()
        {
            NoMapa = true; Morto = false; Sentado = false; Estado = "No mapa"; Envia(new Msg(0x7D)); tTick = DateTime.UtcNow;
            string t; Dados.Mapas.TryGetValue(NomeMapa, out t);
            L("Mapa", "Entrou em " + NomeMapa + (string.IsNullOrEmpty(t) ? "" : " - " + t) + " (" + Eu + ")");
        }
        void LePers(byte[] d, int ini)
        {
            for (int o = ini; o + 175 <= d.Length; o += 175)
            {
                int sl = d[o + 138]; if (pers.Any(p => p.Slot == sl)) continue;
                pers.Add(new Pers { Slot = sl, Nome = Msg.Txt(d, o + 108, 24), Nivel = Msg.U16(d, o + 92) });
                L("Rede", "Slot " + sl + ": " + pers.Last().Nome + " (nível " + pers.Last().Nivel + ")");
            }
        }
        void Escolhe()
        {
            if (escolheu) return; var p = pers.FirstOrDefault(x => x.Slot == Cfg.Slot);
            if (p == null) { parou = true; L("Erro", "Não há personagem no slot " + Cfg.Slot + "."); Fecha(); rodando = false; Estado = "Parado"; return; }
            escolheu = true; Nome = p.Nome; L("Rede", "Personagem escolhido: " + Nome); Envia(new Msg(0x66).B(p.Slot));
        }
        void Unidade(byte[] d, int anda, int pos, int hp, int nome)
        {
            uint id = Msg.U32(d, 5); if (id == aid) return; Ser s;
            if (!Seres.TryGetValue(id, out s)) Seres[id] = s = new Ser { Id = id };
            s.Tipo = d[4]; s.Vel = Msg.U16(d, 13); s.Job = Msg.U16(d, 23); s.Nome = Msg.Txt(d, nome, d.Length - nome);
            if (Msg.I32(d, hp) > 0) { s.HpMax = Msg.I32(d, hp); s.Hp = Msg.I32(d, hp + 4); }
            if (anda == 0) s.Fixa(Msg.Pos(d, pos)); else { Pt a, b; Msg.Mov(d, pos, out a, out b); s.Move(a, b); }
        }
        bool EhMonstro(Ser s) { return s.Tipo == 5; }
        void Sumiu(uint id, int tipo)
        {
            if (id == aid) { if (tipo == 1) Morri(); return; }
            Ser s; if (!Seres.TryGetValue(id, out s)) return;
            if (tipo == 1)
            {
                if (id == Alvo) { Mortos++; ondeMatei.Add(s.Pos); if (ondeMatei.Count > 20) ondeMatei.RemoveAt(0); tAcao = DateTime.UtcNow.AddMilliseconds(300); L("Combate", "Matou " + Dados.Monstro(s.Job) + " (total " + Mortos + ")"); }
            }
            if (id == Alvo) Alvo = 0; Seres.Remove(id);
        }
        void Morri()
        {
            if (Morto) return; Morto = true; Mortes++; Hp = 0; tMorte = DateTime.UtcNow; Alvo = 0; Estado = "Morto"; L("Combate", "O personagem morreu.");
        }
        void Dano(uint de, uint em, int dano, int skill, int acao)
        {
            Ser s;
            if (acao == 2 || acao == 3) return; // sentar / levantar
            if (de == aid && Seres.TryGetValue(em, out s))
            {
                tDano = DateTime.UtcNow;
                L("Combate", (skill > 0 ? Dados.Skill(skill) : "Ataque") + " em " + Dados.Monstro(s.Job) + ": " + (dano > 0 ? dano + " de dano" : "errou"));
            }
            else if (em == aid && Seres.TryGetValue(de, out s))
            {
                s.MeBateu = tAgredido = DateTime.UtcNow; Sentado = false;
                L("Combate", (EhMonstro(s) ? Dados.Monstro(s.Job) : s.Nome) + " atacou você: " + (dano > 0 ? dano + " de dano" : "errou"));
            }
            else if (de != aid && Seres.TryGetValue(em, out s) && Seres.ContainsKey(de) && Seres[de].Tipo == 0) s.TocadoOutro = DateTime.UtcNow;
        }
        void Tira(int ix, int q) { Inv v; if (Inventario.TryGetValue(ix, out v)) { v.Qtd -= q; if (v.Qtd <= 0) Inventario.Remove(ix); } }
        void Param(int p, long v)
        {
            switch (p)
            {
                case 0: if (v > 0) vel = (int)v; break;
                case 1: if (v > Exp && Exp > 0) L("Exp", "+" + (v - Exp) + " de experiência"); Exp = v; break;
                case 2: ExpJob = v; break;
                case 5: Hp = (int)v; if (Hp <= 0 && NoMapa) Morri(); break;
                case 6: HpMax = (int)v; break;
                case 7: Sp = (int)v; break;
                case 8: SpMax = (int)v; break;
                case 11: if (Nivel > 0 && v > Nivel) L("Exp", "Subiu para o nível " + v + "!"); Nivel = (int)v; break;
                case 20: Zeny = v; break;
                case 22: ExpProx = v; break;
                case 23: ExpJobProx = v; break;
                case 24: Peso = (int)v; break;
                case 25: PesoMax = (int)v; break;
                case 55: NivelJob = (int)v; break;
            }
        }

        // ---------- armazem ----------
        void Menu(byte[] d)
        {
            uint npc = Msg.U32(d, 4); tNpc = DateTime.UtcNow; var op = Msg.Txt(d, 8, d.Length - 8).Split(':');
            int k = Array.FindIndex(op, x => x.ToLowerInvariant().Contains("storage") || x.ToLowerInvariant().Contains("armaz"));
            if (k < 0) { L("NPC", "Esse NPC não oferece armazém: " + string.Join(" / ", op)); Envia(new Msg(0xB8).I(npc).B(255)); npcFalando = 0; return; }
            L("NPC", "Escolheu: " + op[k]); Envia(new Msg(0xB8).I(npc).B(k + 1));
        }
        void Abriu() { if (!armazemAberto) { armazemAberto = true; tNpc = DateTime.UtcNow; L("Armazém", "Armazém aberto."); } }
        void Guardar()
        {
            Estado = "Indo ao armazém";
            if (armazemAberto)
            {
                Estado = "Guardando itens"; if (Seg(tNpc) < 0.35) return;
                var fica = Config.Ids(Cfg.NaoGuardar); fica.Add(Cfg.CuraItem);
                var v = Inventario.Values.FirstOrDefault(x => !x.Vestido && x.Qtd > 0 && !fica.Contains(x.Item) && !naoCoube.Contains(x.Idx));
                tNpc = DateTime.UtcNow;
                if (v != null)
                {
                    if (ultimoIdx == v.Idx && ultimaQtd == v.Qtd) { naoCoube.Add(v.Idx); L("Armazém", "Não aceitou " + Dados.Item(v.Item) + "."); return; }
                    ultimoIdx = v.Idx; ultimaQtd = v.Qtd; Envia(new Msg(0x364).S(v.Idx).I(v.Qtd)); Guardados += v.Qtd;
                    L("Armazém", "Guardando " + v.Qtd + "x " + Dados.Item(v.Item)); return;
                }
                Envia(new Msg(0x193)); armazemAberto = false; guardando = false; npcTent = 0; naoCoube.Clear(); ultimoIdx = -1;
                L("Armazém", "Pronto. Peso: " + Pc(Peso, PesoMax) + "%.");
                if (Pc(Peso, PesoMax) >= Cfg.PesoGuardar) { tGuardaPausa = DateTime.UtcNow.AddMinutes(10); L("Armazém", "O peso continua alto. Nova tentativa em 10 minutos."); }
                return;
            }
            if (NomeMapa != Cfg.NpcMapa) { Viaja(Cfg.NpcMapa); return; }
            var alvo = new Pt(Cfg.NpcX, Cfg.NpcY);
            if (!Vai(alvo, 4)) return;
            if (Seg(tNpc) < 5) return;
            if (++npcTent > 4) { guardando = false; npcTent = 0; tGuardaPausa = DateTime.UtcNow.AddMinutes(10); L("Erro", "Não consegui abrir o armazém. Confira a posição do NPC. Volto a tentar em 10 minutos."); return; }
            var n = Seres.Values.Where(s => (s.Tipo == 6 || s.Tipo == 1) && s.Pos.Dist(alvo) <= 2).OrderBy(s => s.Pos.Dist(alvo)).FirstOrDefault();
            tNpc = DateTime.UtcNow;
            if (n == null) { L("NPC", "Nenhum NPC em " + alvo + "."); return; }
            L("NPC", "Falando com " + n.Nome); Envia(new Msg(0x90).I(n.Id).B(1));
        }
        HashSet<int> naoCoube = new HashSet<int>(); int ultimoIdx = -1, ultimaQtd;

        // ---------- movimento ----------
        bool semCaminho;
        bool Vai(Pt d, int raio)
        {
            semCaminho = false; var eu = Eu; if (eu.Dist(d) <= raio) { CaminhoAtual = new List<Pt>(); return true; }
            if (Sentado) { Levanta(); return false; }
            if (Seg(tAnda) < 0.25) return false;
            if (!Parado && andando.Count > 0 && eu.Dist(andando[andando.Count - 1]) > 2 && Seg(tAnda) < 1.0) return false;
            var m = Dados.AbrirMapa(NomeMapa); if (m == null) { semCaminho = true; return false; }
            var c = m.Caminho(eu, d, raio); if (c == null) { semCaminho = true; return false; }
            CaminhoAtual = c; tAnda = DateTime.UtcNow; if (c.Count == 0) return true;
            Envia(new Msg(0x35F).R(Msg.Pos(c[Math.Min(c.Count, 11) - 1], 0))); return false;
        }
        Pt? foraPortal; Portal rota; string rotaChave = "";
        void Viaja(string para)
        {
            string k = NomeMapa + ">" + para;
            if (rotaChave != k) { rota = Dados.Rota(NomeMapa, para, Eu); rotaChave = k; if (rota != null) L("Mapa", "Indo para " + para + " pelo portal em " + rota.Entrada + "."); }
            if (rota == null) { if (Seg(tAcao) > 15) { L("Erro", "Não achei caminho a pé de " + NomeMapa + " até " + para + "."); tAcao = DateTime.UtcNow; } return; }
            if (Eu.Dist(rota.Entrada) == 0 && Parado)
            {   // esta em cima do portal e nada aconteceu: sai e entra de novo
                if (Seg(tAnda) < 2) return; var m = Dados.AbrirMapa(NomeMapa);
                for (int i = 0; i < 60; i++) { var q = new Pt(rota.Entrada.X + rnd.Next(-6, 7), rota.Entrada.Y + rnd.Next(-6, 7)); if (q.Dist(rota.Entrada) < 4) continue; var c = m.Caminho(Eu, q, 0); if (c != null && c.Count < 12) { foraPortal = q; break; } }
            }
            if (foraPortal != null) { if (Vai(foraPortal.Value, 0) || semCaminho) foraPortal = null; return; }
            Vai(rota.Entrada, 0);
            if (semCaminho) Vai(rota.Entrada, 1);
        }
        void Senta() { Sentado = true; tAcao = DateTime.UtcNow; Envia(new Msg(0x437).I(0).B(2)); L("Sistema", "Sentou para recuperar HP."); }
        void Levanta() { Sentado = false; tAnda = DateTime.UtcNow; Envia(new Msg(0x437).I(0).B(3)); L("Sistema", "Levantou."); }

        // ---------- decisoes ----------
        static int Pc(int a, int b) { return b <= 0 ? 0 : (int)(100L * a / b); }
        void LoopDecide()
        {
            while (rodando)
            {
                Thread.Sleep(100);
                try { lock (Trava) if (NoMapa && rodando) Decide(); }
                catch (Exception e) { L("Erro", "Falha interna: " + e.Message); Thread.Sleep(1000); }
            }
        }
        void Decide()
        {
            if (Seg(tTick) > 10) { tTick = DateTime.UtcNow; Envia(new Msg(0x360).I(Environment.TickCount)); }
            if (Morto) { if (Seg(tMorte) > 3) { tMorte = DateTime.UtcNow; L("Sistema", "Voltando ao ponto de retorno."); Envia(new Msg(0xB2).B(0)); } return; }
            if (HpMax <= 0) return;
            int hp = Pc(Hp, HpMax);
            if (Cfg.CuraItem > 0 && hp < Cfg.CuraHp && Seg(tPocao) > 0.6)
            {
                var p = Inventario.Values.FirstOrDefault(x => x.Item == Cfg.CuraItem && x.Qtd > 0);
                if (p != null) { tPocao = DateTime.UtcNow; Envia(new Msg(0x439).S(p.Idx).I(aid)); L("Cura", "Usou " + Dados.Item(p.Item) + " (HP " + hp + "%)"); }
            }
            if (DateTime.UtcNow < castFim || DateTime.UtcNow < tAcao && Alvo == 0) return;

            var agressor = Seres.Values.Where(s => EhMonstro(s) && Seg(s.MeBateu) < 6).OrderBy(s => s.Pos.Dist(Eu)).FirstOrDefault();
            if (agressor == null && !guardando)
            {
                if (Sentado) { Estado = "Descansando"; if (hp >= Cfg.LevantarHp) Levanta(); return; }
                if (hp < Cfg.SentarHp && Alvo == 0) { Senta(); return; }
            }
            if (Sentado && agressor != null) { Levanta(); return; }
            if (UsaMacro("Eu", null)) return;

            if (Cfg.Guardar && !guardando && Pc(Peso, PesoMax) >= Cfg.PesoGuardar && DateTime.UtcNow > tGuardaPausa)
            { guardando = true; Alvo = 0; npcTent = 0; tNpc = DateTime.MinValue; L("Armazém", "Peso em " + Pc(Peso, PesoMax) + "%. Indo guardar os itens."); }

            if (Alvo == 0 && Cfg.Defender && agressor != null && !armazemAberto) Mira(agressor);
            if (Alvo != 0) { Ataca(); return; }
            if (guardando) { Guardar(); return; }
            if (NomeMapa != Cfg.Mapa) { Estado = "Viajando para " + Cfg.Mapa; Viaja(Cfg.Mapa); return; }

            var it = EscolheItem(); var mo = EscolheMonstro();
            if (it != null && (Cfg.LootAntes || mo == null)) { Pega(it); return; }
            if (mo != null) { Mira(mo); Ataca(); return; }

            Estado = "Procurando monstros";
            if (passeio == null || Eu.Dist(passeio.Value) <= 3) passeio = Dados.AbrirMapa(NomeMapa).Sorteia(rnd);
            Vai(passeio.Value, 3); if (semCaminho) passeio = null;
        }
        bool Ignorado(uint id) { DateTime t; return ignorar.TryGetValue(id, out t) && DateTime.UtcNow < t; }
        Ser EscolheMonstro()
        {
            var m = Dados.AbrirMapa(NomeMapa); var eu = Eu;
            foreach (var s in Seres.Values.Where(x => EhMonstro(x) && Cfg.Monstros.Contains(x.Job) && !Ignorado(x.Id) && !(Cfg.NaoRoubar && Seg(x.TocadoOutro) < 10)).OrderBy(x => x.Pos.Dist(eu)).ToList())
            {
                var c = m.Caminho(eu, s.Pos, 1); if (c != null && c.Count <= 40) return s;
                ignorar[s.Id] = DateTime.UtcNow.AddSeconds(15);
            }
            return null;
        }
        void Mira(Ser s)
        {
            Alvo = s.Id; tAlvo = tDano = DateTime.UtcNow; tAtaque = DateTime.MinValue; usoNoAlvo.Clear(); passeio = null;
            L("Combate", "Alvo: " + Dados.Monstro(s.Job) + " em " + s.Pos);
        }
        void Larga(string motivo) { L("Combate", "Largou o alvo: " + motivo); ignorar[Alvo] = DateTime.UtcNow.AddSeconds(30); Alvo = 0; }
        void Ataca()
        {
            Ser s; if (!Seres.TryGetValue(Alvo, out s)) { Alvo = 0; return; }
            Estado = "Atacando " + Dados.Monstro(s.Job);
            if (Cfg.NaoRoubar && Seg(s.TocadoOutro) < 3 && Seg(s.MeBateu) > 6) { Larga("outro jogador está atacando."); return; }
            if (Seg(tDano) > 15) { Larga("não consegui acertar em 15 segundos."); return; }
            if (UsaMacro("Monstro", s) || UsaMacro("Chao", s)) return;
            if (!Cfg.UsarAtaque)
            {
                int r = Cfg.Macros.Where(x => x.Ativo && x.Alvo != "Eu").Select(x => AlcanceSkill(x)).DefaultIfEmpty(1).Min();
                Vai(s.Pos, r); if (semCaminho) Larga("sem caminho até ele."); return;
            }
            int al = Cfg.Alcance > 0 ? Cfg.Alcance : Alcance;
            if (!Vai(s.Pos, al)) { tAtaque = DateTime.MinValue; if (semCaminho) Larga("sem caminho até ele."); return; }
            if (Seg(tAtaque) > 2) { tAtaque = DateTime.UtcNow; Envia(new Msg(0x437).I(s.Id).B(7)); }
        }
        int AlcanceSkill(Macro m) { int[] i; int r = MinhasSkills.TryGetValue(m.SkillId, out i) ? Math.Abs(i[1]) : 1; return Math.Max(1, Math.Min(r, 14)); }
        bool UsaMacro(string tipo, Ser s)
        {
            if (Seg(tSkill) < 0.5) return false; var eu = Eu;
            foreach (var m in Cfg.Macros)
            {
                int[] info; DateTime u; int n;
                if (!m.Ativo || m.Alvo != tipo || !MinhasSkills.TryGetValue(m.SkillId, out info)) continue;
                if (Pc(Sp, SpMax) < m.SpMin || Pc(Hp, HpMax) > m.HpMax) continue;
                if (usoMacro.TryGetValue(m, out u) && Seg(u) < m.Intervalo) continue;
                if (m.Perto > 0 && Seres.Values.Count(x => EhMonstro(x) && x.Pos.Dist(eu) <= 5) < m.Perto) continue;
                if (s != null)
                {
                    if (!string.IsNullOrWhiteSpace(m.Monstro) && Dados.Monstro(s.Job).IndexOf(m.Monstro.Trim(), StringComparison.OrdinalIgnoreCase) < 0 && m.Monstro.Trim() != s.Job.ToString()) continue;
                    if (m.MaxPorMonstro > 0 && usoNoAlvo.TryGetValue(m, out n) && n >= m.MaxPorMonstro) continue;
                    if (eu.Dist(s.Pos) > AlcanceSkill(m)) continue;
                }
                if (Sentado) { Levanta(); return true; }
                int nv = Math.Min(Math.Max(1, m.Nivel), info[0]);
                if (tipo == "Chao") Envia(new Msg(0xAF4).S(nv).S(m.SkillId).S(s.Pos.X).S(s.Pos.Y).B(0));
                else Envia(new Msg(0x438).S(nv).S(m.SkillId).I(s == null ? aid : s.Id));
                usoMacro[m] = tSkill = DateTime.UtcNow; usoNoAlvo.TryGetValue(m, out n); usoNoAlvo[m] = n + 1; tAtaque = DateTime.MinValue; SkillsUsadas++;
                L("Skill", "Usou " + Dados.Skill(m.SkillId) + " nível " + nv + (s == null ? " em você" : " em " + Dados.Monstro(s.Job)));
                return true;
            }
            return false;
        }
        Chao EscolheItem()
        {
            if (Cfg.Loot == "Nada") return null;
            var so = Config.Ids(Cfg.LootItens); var nao = Config.Ids(Cfg.LootIgnorar); var eu = Eu;
            return Itens.Values.Where(i => DateTime.UtcNow > i.Ignora && !nao.Contains(i.Item) && (Cfg.Loot != "Lista" || so.Contains(i.Item))
                && ondeMatei.Any(p => p.Dist(i.Pos) <= 4)).OrderBy(i => i.Pos.Dist(eu)).FirstOrDefault();
        }
        void Pega(Chao i)
        {
            Estado = "Pegando " + Dados.Item(i.Item);
            if (!Vai(i.Pos, 1)) { if (semCaminho) i.Ignora = DateTime.UtcNow.AddMinutes(5); return; }
            if (++i.Tent > 5) { i.Ignora = DateTime.UtcNow.AddMinutes(5); return; }
            tAcao = DateTime.UtcNow.AddMilliseconds(400); Envia(new Msg(0x362).I(i.Id));
        }
    }
}
