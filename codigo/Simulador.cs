// LightzBot - servidor SIMULADO, so para testar o bot neste PC. Nao e o rAthena.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace LightzBot
{
    public class Simulador
    {
        class Bicho { public uint Id; public int Job, Hp, Max; public string Mapa; public Pt Pos; public DateTime Bate, Anda, Renasce; public bool Bravo; }
        class Queda { public uint Id; public int Item; public Pt Pos; public string Mapa; }
        class Coisa { public int Idx, Item, Qtd; }

        public int Porta, Vel = 150, Forca = 6, PesoMax = 20000;
        public string MapaIni = "prt_fild06"; public Pt PosIni;
        public Dictionary<int, int> Armazem = new Dictionary<int, int>();
        public List<string> Erros = new List<string>();
        static readonly Dictionary<int, int> Tam = new Dictionary<int, int> {
            {0x64,55},{0x65,17},{0x66,3},{0x436,23},{0x7D,2},{0x35F,5},{0x360,6},{0x437,7},{0x438,10},{0xAF4,11},{0x439,8},{0x362,6},{0x364,8},{0x193,2},{0x90,7},{0xB8,7},{0xB9,6},{0x146,6},{0xB2,3},{0x9A1,2}};
        const uint AID = 2000000, CID = 150000, KAFRA = 110000001;
        TcpListener ouve; volatile bool ligado; Random rnd = new Random(7); object trava = new object();
        NetworkStream st; string mapa; Pt pos; List<Pt> cam = new List<Pt>(); DateTime passo, tAtk, tRegen; uint alvo; Pt chegada; bool noPortal, vivo = true, sentado, carregou, aberto;
        int hp = 300, hpMax = 300, sp = 60, spMax = 60, nivel = 4; long exp = 10; uint prox = 1000;
        List<Bicho> bichos = new List<Bicho>(); List<Queda> quedas = new List<Queda>(); Dictionary<int, Coisa> inv = new Dictionary<int, Coisa>(); HashSet<uint> vistos = new HashSet<uint>();

        public void Ligar()
        {
            mapa = MapaIni; pos = PosIni; if (!Dados.AbrirMapa(mapa).Anda(pos.X, pos.Y)) pos = Dados.AbrirMapa(mapa).Sorteia(rnd);
            Poe(501, 30);
            ouve = new TcpListener(IPAddress.Loopback, 0); ouve.Start(); Porta = ((IPEndPoint)ouve.LocalEndpoint).Port; ligado = true;
            new Thread(Aceita) { IsBackground = true }.Start(); new Thread(Mundo) { IsBackground = true }.Start();
        }
        public void Povoar(string m, IEnumerable<int> jobs, int n)
        {
            var js = jobs.ToArray(); if (js.Length == 0) js = new[] { 1002 };
            for (int i = 0; i < n; i++) { var b = new Bicho { Id = 110010000 + prox++, Job = js[i % js.Length], Mapa = m, Max = 55, Hp = 55, Pos = Dados.AbrirMapa(m).Sorteia(rnd) }; bichos.Add(b); }
        }
        public void Desligar() { ligado = false; try { ouve.Stop(); } catch { } }
        void Aceita()
        {
            while (ligado) { try { var c = ouve.AcceptTcpClient(); c.NoDelay = true; new Thread(() => Atende(c)) { IsBackground = true }.Start(); } catch { } }
        }
        void Atende(TcpClient c)
        {
            var s = c.GetStream(); var le = new Leitor(); var b = new byte[8192]; int n;
            try
            {
                while (ligado && (n = s.Read(b, 0, b.Length)) > 0)
                {
                    le.Por(b, n); byte[] m;
                    while ((m = le.Proxima(i => { int t; return Tam.TryGetValue(i, out t) ? t : 0; })) != null) lock (trava) Trata(s, m);
                }
            }
            catch (System.IO.IOException) { }
            catch (Exception e) { Erros.Add(e.Message); }
            lock (trava) if (st == s) { st = null; carregou = false; }
            c.Close();
        }
        void E(NetworkStream s, byte[] b)
        {
            int t; int id = Msg.U16(b, 0);
            if (!Dados.Tamanhos.TryGetValue(id, out t) || (t > 0 && t != b.Length) || (t < 0 && Msg.U16(b, 2) != b.Length)) Erros.Add("Simulador montou 0x" + id.ToString("X4") + " com " + b.Length + " bytes; tabela diz " + t);
            try { if (s != null) s.Write(b, 0, b.Length); } catch { }
        }
        void P(int p, long v) { E(st, p == 1 || p == 2 || p == 22 || p == 23 ? new Msg(0xACB).S(p).L(v).Fim() : new Msg(p == 20 ? 0xB1 : 0xB0).S(p).I(v).Fim()); }
        int Peso() { return inv.Values.Sum(x => x.Qtd * Dados.Peso(x.Item)); }

        void Trata(NetworkStream s, byte[] d)
        {
            Bicho b; Pt q;
            switch (Msg.U16(d, 0))
            {
                case 0x64:
                    E(s, new Msg(0xAC4).S(0).I(11).I(AID).I(22).I(0).Z(26).B(1).Z(17).R(new byte[] { 127, 0, 0, 1 }).S(Porta).T("Simulado", 20).S(1).S(0).S(0).Z(128).FimVar()); return;
                case 0x65:
                    s.Write(BitConverter.GetBytes(AID), 0, 4);
                    E(s, new Msg(0x82D).S(0).B(9).B(0).B(0).B(9).B(9).Z(20).FimVar()); E(s, new Msg(0x6B).S(0).B(15).B(9).B(9).Z(20).FimVar()); E(s, new Msg(0x9A0).I(3).Fim()); return;
                case 0x9A1:
                    E(s, new Msg(0xB72).S(0).I(CID).Z(80).S(0).Z(6).S(nivel).Z(14).T("Teste", 24).Z(6).B(0).B(0).S(0).T(mapa + ".gat", 16).Z(16).B(1).FimVar()); return;
                case 0x66: E(s, new Msg(0xAC5).I(CID).T(mapa + ".gat", 16).R(new byte[] { 127, 0, 0, 1 }).S(Porta).Z(128).Fim()); return;
                case 0x436:
                    if (Msg.U32(d, 2) != AID || Msg.U32(d, 6) != CID || Msg.U32(d, 10) != 11) { Erros.Add("Entrada no mapa com dados errados"); return; }
                    st = s; E(s, new Msg(0x283).I(AID).Fim()); E(s, new Msg(0x2EB).I(0).R(Msg.Pos(pos, 0)).B(5).B(5).S(0).Fim()); return;
                case 0x7D: Carrega(); return;
                case 0x360: E(s, new Msg(0x7F).I(Environment.TickCount).Fim()); return;
                case 0x35F:
                    if (!vivo || sentado) return; q = Msg.Pos(d, 2); var c = Dados.AbrirMapa(mapa).Caminho(pos, q, 0);
                    if (c == null || c.Count > 17) { Erros.Add("Passo recusado: " + pos + " -> " + q); return; }
                    alvo = 0; cam = c; passo = DateTime.UtcNow; E(s, new Msg(0x87).I(0).R(Msg.Mov(pos, q)).Fim()); return;
                case 0x437:
                    if (d[6] == 2) sentado = true; else if (d[6] == 3) sentado = false; else if (vivo && !sentado) alvo = Msg.U32(d, 2); return;
                case 0x438:
                    int sk = Msg.U16(d, 4); if (!vivo || sentado) return;
                    if (sp < 8) { E(s, new Msg(0x110).S(sk).I(0).I(0).B(0).B(1).Fim()); return; }
                    if (sk == 28 && Msg.U32(d, 6) == AID) { sp -= 8; hp = Math.Min(hpMax, hp + 60); P(7, sp); P(5, hp); return; }
                    b = bichos.FirstOrDefault(x => x.Id == Msg.U32(d, 6) && x.Hp > 0 && x.Mapa == mapa); if (b == null || b.Pos.Dist(pos) > 9) return;
                    sp -= 8; P(7, sp); E(s, new Msg(0x1DE).S(sk).I(AID).I(b.Id).I(0).I(500).I(500).I(35).S(Msg.U16(d, 2)).S(1).B(6).Fim()); Fere(b, 35); return;
                case 0x439:
                    Coisa it; if (!inv.TryGetValue(Msg.U16(d, 2), out it)) return;
                    it.Qtd--; if (it.Qtd <= 0) inv.Remove(it.Idx); hp = Math.Min(hpMax, hp + 45); E(s, new Msg(0x1C8).S(it.Idx).I(it.Item).I(AID).S(it.Qtd).B(1).Fim()); P(5, hp); P(24, Peso()); return;
                case 0x362:
                    var k = quedas.FirstOrDefault(x => x.Id == Msg.U32(d, 2)); if (k == null || k.Pos.Dist(pos) > 2) return;
                    quedas.Remove(k); E(s, new Msg(0xA1).I(k.Id).Fim()); int ix = Poe(k.Item, 1);
                    E(s, new Msg(0xB41).S(ix).S(1).I(k.Item).B(1).B(0).Z(16).I(0).B(3).B(0).Z(36).Fim()); P(24, Peso()); return;
                case 0x90: if (Msg.U32(d, 2) == KAFRA) { E(s, Dialogo("Bem-vindo (simulado).")); E(s, new Msg(0xB5).I(KAFRA).Fim()); } return;
                case 0xB9: var t = System.Text.Encoding.UTF8.GetBytes("Save:Use Storage:Cancel\0"); E(s, new Msg(0xB7).S(0).I(KAFRA).R(t).FimVar()); return;
                case 0xB8: E(s, new Msg(0xB6).I(KAFRA).Fim()); if (d[6] == 2) { aberto = true; E(s, new Msg(0xB08).S(0).B(2).B(0).FimVar()); E(s, new Msg(0xB0B).B(2).B(0).Fim()); E(s, new Msg(0xF2).S(Armazem.Count).S(600).Fim()); } return;
                case 0x364:
                    Coisa g; int qt = Msg.I32(d, 4); if (!aberto || !inv.TryGetValue(Msg.U16(d, 2), out g) || qt > g.Qtd || qt < 1) return;
                    int ja; Armazem.TryGetValue(g.Item, out ja); Armazem[g.Item] = ja + qt; g.Qtd -= qt; if (g.Qtd == 0) inv.Remove(g.Idx); E(s, new Msg(0xAF).S(g.Idx).S(qt).Fim()); P(24, Peso()); return;
                case 0x193: aberto = false; E(s, new Msg(0xF8).Fim()); return;
                case 0xB2: if (!vivo) { vivo = true; hp = hpMax / 2; Muda("prontera", new Pt(273, 200)); } return;
            }
        }
        static byte[] Dialogo(string t) { return new Msg(0xB4).S(0).I(KAFRA).T(t, System.Text.Encoding.UTF8.GetByteCount(t) + 1).FimVar(); }
        int Poe(int item, int q)
        {
            var e = inv.Values.FirstOrDefault(x => x.Item == item); if (e != null) { e.Qtd += q; return e.Idx; }
            int i = 2; while (inv.ContainsKey(i)) i++; inv[i] = new Coisa { Idx = i, Item = item, Qtd = q }; return i;
        }
        void Muda(string m, Pt p) { mapa = m; pos = chegada = p; noPortal = true; cam.Clear(); alvo = 0; carregou = false; E(st, new Msg(0x91).T(m + ".gat", 16).S(p.X).S(p.Y).Fim()); }
        void Carrega()
        {
            carregou = true; vistos.Clear();
            E(st, new Msg(0xB08).S(0).B(0).B(0).FimVar()); var m = new Msg(0xB09).S(0).B(0);
            foreach (var i in inv.Values) m.S(i.Idx).I(i.Item).B(3).S(i.Qtd).I(0).Z(16).I(0).B(1);
            E(st, m.FimVar()); E(st, new Msg(0xB0B).B(0).B(0).Fim());
            P(0, Vel); P(6, hpMax); P(5, hp); P(8, spMax); P(7, sp); P(11, nivel); P(55, 1); P(25, PesoMax); P(24, Peso()); P(22, 500); P(1, exp); P(20, 1000);
            E(st, new Msg(0xB32).S(0).S(5).I(1).S(10).S(8).S(1).B(0).S(0).S(19).I(1).S(10).S(8).S(9).B(0).S(0).S(28).I(16).S(10).S(8).S(9).B(0).S(0).FimVar());
            E(st, new Msg(0x13A).S(1).Fim());
        }
        static byte[] Ficha(int tipo, uint id, int job, Pt p, int h, int mx, string nome)
        {
            return new Msg(0x9FF).S(0).B(tipo).I(id).I(0).S(200).S(0).S(0).I(0).S(job).S(0).I(0).I(0).S(0).S(0).S(0).S(0).S(0).S(0).S(0).I(0).S(0).S(0).I(0).B(0).B(0).R(Msg.Pos(p, 0)).B(5).B(5).B(0).S(1).S(0).I(mx).I(h).B(0).S(0).T(nome, 24).FimVar();
        }
        static byte[] FichaMov(Bicho b, Pt para)
        {
            return new Msg(0x9FD).S(0).B(5).I(b.Id).I(0).S(200).S(0).S(0).I(0).S(b.Job).S(0).I(0).I(0).S(0).I(0).S(0).S(0).S(0).S(0).S(0).S(0).I(0).S(0).S(0).I(0).B(0).B(0).R(Msg.Mov(b.Pos, para)).B(5).B(5).S(1).S(0).I(b.Max).I(b.Hp).B(0).S(0).T(Dados.Monstro(b.Job), 24).FimVar();
        }
        void Fere(Bicho b, int dano)
        {
            b.Bravo = true; b.Hp -= dano; if (b.Hp > 0) { E(st, new Msg(0x977).I(b.Id).I(b.Hp).I(b.Max).Fim()); return; }
            E(st, new Msg(0x80).I(b.Id).B(1).Fim()); vistos.Remove(b.Id); b.Renasce = DateTime.UtcNow.AddSeconds(8); if (alvo == b.Id) alvo = 0; exp += 7; P(1, exp);
            int[] drops = b.Job == 1007 ? new[] { 914, 949 } : b.Job == 1063 ? new[] { 705, 949 } : new[] { 909, 512 };
            foreach (var i in drops) { var k = new Queda { Id = 50000 + prox++, Item = i, Pos = b.Pos, Mapa = mapa }; quedas.Add(k); E(st, new Msg(0xADD).I(k.Id).I(i).S(3).B(1).S(k.Pos.X).S(k.Pos.Y).B(3).B(3).S(1).B(0).S(0).Fim()); }
        }
        void Mundo() { while (ligado) { Thread.Sleep(20); try { lock (trava) if (st != null && carregou) Vida(); } catch (Exception e) { Erros.Add("Simulador: " + e.Message); } } }
        void Vida()
        {
            var ja = DateTime.UtcNow; var m = Dados.AbrirMapa(mapa);
            while (cam.Count > 0)
            {
                var p = cam[0]; double custo = p.X != pos.X && p.Y != pos.Y ? Vel * 1.4 : Vel; if ((ja - passo).TotalMilliseconds < custo) break;
                pos = p; passo = passo.AddMilliseconds(custo); cam.RemoveAt(0); if (noPortal && pos.Dist(chegada) > 1) noPortal = false;
                List<Portal> ps; if (Dados.Portais.TryGetValue(mapa, out ps)) { var w = ps.FirstOrDefault(x => x.Entrada.Dist(pos) <= 1 && !noPortal && Dados.Mapas.ContainsKey(x.Para)); if (w != null) { Muda(w.Para, w.Saida); return; } }
            }
            var kp = new Pt(282, 200); if (mapa == "prontera" && pos.Dist(kp) < 15 && vistos.Add(KAFRA)) E(st, Ficha(6, KAFRA, 117, kp, 0, 0, "Kafra (simulada)"));
            if ((ja - tRegen).TotalSeconds > 2 && vivo) { tRegen = ja; hp = Math.Min(hpMax, hp + (sentado ? 30 : 3)); sp = Math.Min(spMax, sp + 5); P(5, hp); P(7, sp); }
            foreach (var b in bichos.Where(x => x.Mapa == mapa))
            {
                if (b.Hp <= 0) { if (ja > b.Renasce) { b.Hp = b.Max; b.Pos = m.Sorteia(rnd); b.Bravo = false; } continue; }
                int d = b.Pos.Dist(pos);
                if (d > 16) { if (vistos.Remove(b.Id)) E(st, new Msg(0x80).I(b.Id).B(0).Fim()); }
                else if (vistos.Add(b.Id)) E(st, Ficha(5, b.Id, b.Job, b.Pos, b.Hp, b.Max, Dados.Monstro(b.Job)));
                if (b.Bravo && vivo && d <= 16)
                {
                    if (d > 1 && (ja - b.Anda).TotalMilliseconds > 250) { var c = m.Caminho(b.Pos, pos, 1); b.Anda = ja; if (c != null && c.Count > 0) { E(st, FichaMov(b, c[0])); b.Pos = c[0]; } }
                    else if (d <= 1 && (ja - b.Bate).TotalSeconds > 1.4)
                    {
                        b.Bate = ja; int dn = Forca + rnd.Next(4); hp = Math.Max(0, hp - dn); E(st, new Msg(0x8C8).I(b.Id).I(AID).I(0).I(500).I(300).I(dn).B(0).S(1).B(0).I(0).Fim()); P(5, hp);
                        if (hp == 0) { vivo = false; alvo = 0; cam.Clear(); E(st, new Msg(0x80).I(AID).B(1).Fim()); return; }
                    }
                }
                else if (vistos.Contains(b.Id) && rnd.Next(250) == 0) { var p = new Pt(b.Pos.X + rnd.Next(-2, 3), b.Pos.Y + rnd.Next(-2, 3)); if (m.Anda(p.X, p.Y) && p.Dist(b.Pos) > 0) { E(st, FichaMov(b, p)); b.Pos = p; } }
            }
            if (alvo != 0 && vivo && (ja - tAtk).TotalMilliseconds > 700)
            {
                var b = bichos.FirstOrDefault(x => x.Id == alvo && x.Hp > 0 && x.Mapa == mapa); if (b == null) { alvo = 0; return; }
                if (b.Pos.Dist(pos) > 1) return; tAtk = ja; cam.Clear(); int dn = rnd.Next(5) == 0 ? 0 : 12 + rnd.Next(6);
                E(st, new Msg(0x8C8).I(AID).I(b.Id).I(0).I(500).I(300).I(dn).B(0).S(1).B(0).I(0).Fim()); Fere(b, dn);
            }
        }
    }
}
