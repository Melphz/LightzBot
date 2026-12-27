// LightzBot - dados, mapas, caminhos e formato das mensagens (rAthena 20211103)
// Licenca: GPL v2 ou superior (usa tabelas e mapas do projeto OpenKore).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;

namespace LightzBot
{
    public class Macro
    {
        public bool Ativo = true;
        public int SkillId;
        public int Nivel = 1;
        public string Alvo = "Monstro";      // Monstro | Eu | Chao
        public string Monstro = "";          // vazio = qualquer um da caca
        public int SpMin = 10;               // so usa com SP % acima disto
        public int HpMax = 100;              // so usa com HP % ate isto
        public int Perto = 0;                // minimo de monstros perto
        public double Intervalo = 2;         // segundos entre usos
        public int MaxPorMonstro = 0;        // 0 = sem limite
    }

    public class Config
    {
        public string Host = "127.0.0.1";
        public int Porta = 6900;
        public string Usuario = "";
        public int Slot = 0;
        public string Mapa = "prt_fild06";
        public List<int> Monstros = new List<int>();
        public bool Defender = true;
        public bool NaoRoubar = true;
        public string Loot = "Tudo";         // Tudo | Lista | Nada
        public string LootItens = "";        // IDs separados por virgula
        public string LootIgnorar = "";
        public bool LootAntes = true;        // pegar itens antes do proximo monstro
        public bool UsarAtaque = true;       // ataque normal entre as skills
        public int Alcance = 0;              // 0 = o que o servidor informar
        public int CuraItem = 501;
        public int CuraHp = 50;
        public int SentarHp = 25;
        public int LevantarHp = 80;
        public int PesoGuardar = 70;
        public bool Guardar = true;
        public string NpcMapa = "prontera";
        public int NpcX = 282;
        public int NpcY = 200;
        public string NaoGuardar = "501";    // IDs que ficam no inventario
        public List<Macro> Macros = new List<Macro>();

        public static Config Abrir(string arq)
        {
            return new JavaScriptSerializer().Deserialize<Config>(File.ReadAllText(arq, Encoding.UTF8));
        }
        public void Salvar(string arq)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(arq));
            File.WriteAllText(arq, new JavaScriptSerializer().Serialize(this), new UTF8Encoding(false));
        }
        public static HashSet<int> Ids(string s)
        {
            var r = new HashSet<int>();
            foreach (var p in (s ?? "").Split(new[] { ',', ';', ' ', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int v; if (int.TryParse(p, out v)) r.Add(v);
            }
            return r;
        }
    }

    // Este bot e para servidor particular: so conecta neste PC ou na rede local.
    public static class Rede
    {
        public static IPAddress Resolver(string host)
        {
            IPAddress ip;
            if (!IPAddress.TryParse(host, out ip))
                ip = Dns.GetHostAddresses(host).FirstOrDefault(a => a.GetAddressBytes().Length == 4);
            if (ip == null || !Local(ip))
                throw new Exception("O endereço " + host + " não é deste PC nem da rede local. Este bot só funciona em servidor particular.");
            return ip;
        }
        public static bool Local(IPAddress ip)
        {
            var b = ip.GetAddressBytes();
            if (b.Length != 4) return false;
            return b[0] == 127 || b[0] == 10 || (b[0] == 192 && b[1] == 168) || (b[0] == 172 && b[1] >= 16 && b[1] <= 31);
        }
    }

    public struct Pt
    {
        public int X, Y;
        public Pt(int x, int y) { X = x; Y = y; }
        public int Dist(Pt o) { return Math.Max(Math.Abs(X - o.X), Math.Abs(Y - o.Y)); }
        public override string ToString() { return X + ", " + Y; }
    }

    public class Portal { public string De, Para; public Pt Entrada, Saida; }

    public class Mapa
    {
        public string Nome; public int W, H; byte[] c;
        public Mapa(string nome, byte[] d)
        {
            // arquivo de mapa do OpenKore: largura, altura e 1 byte por celula
            Nome = nome; W = BitConverter.ToUInt16(d, 0); H = BitConverter.ToUInt16(d, 2);
            if (d.Length < 4 + W * H) throw new Exception("Mapa incompleto: " + nome);
            c = new byte[W * H]; Buffer.BlockCopy(d, 4, c, 0, c.Length);
        }
        public bool Anda(int x, int y) { return x >= 0 && y >= 0 && x < W && y < H && (c[y * W + x] & 1) != 0; }
        public bool Agua(int x, int y) { return (c[y * W + x] & 4) != 0; }

        // A*: devolve os passos (sem a origem) ate ficar a "raio" celulas do destino; null = sem caminho.
        public List<Pt> Caminho(Pt a, Pt b, int raio)
        {
            var saida = new List<Pt>();
            if (a.Dist(b) <= raio) return saida;
            if (a.X < 0 || a.Y < 0 || a.X >= W || a.Y >= H) return null;
            var g = new int[W * H]; var pai = new int[W * H]; var fechado = new bool[W * H];
            for (int i = 0; i < g.Length; i++) { g[i] = int.MaxValue; pai[i] = -1; }
            var fila = new Fila();
            int s = a.Y * W + a.X; g[s] = 0; fila.Por(s, 0);
            while (fila.Qtd > 0)
            {
                int n = fila.Tirar(); if (fechado[n]) continue; fechado[n] = true;
                int x = n % W, y = n / W;
                if (new Pt(x, y).Dist(b) <= raio)
                {
                    while (n != s) { saida.Add(new Pt(n % W, n / W)); n = pai[n]; }
                    saida.Reverse(); return saida;
                }
                for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++)
                    {
                        if (dx == 0 && dy == 0) continue;
                        if (!Anda(x + dx, y + dy)) continue;
                        if (dx != 0 && dy != 0 && (!Anda(x + dx, y) || !Anda(x, y + dy))) continue;
                        int m = (y + dy) * W + x + dx; if (fechado[m]) continue;
                        int ng = g[n] + (dx != 0 && dy != 0 ? 14 : 10);
                        if (ng < g[m])
                        {
                            g[m] = ng; pai[m] = n;
                            int ax = Math.Abs(x + dx - b.X), ay = Math.Abs(y + dy - b.Y);
                            fila.Por(m, ng + 10 * Math.Max(ax, ay) + 4 * Math.Min(ax, ay));
                        }
                    }
            }
            return null;
        }
        class Fila
        {
            List<long> h = new List<long>();
            public int Qtd { get { return h.Count; } }
            public void Por(int no, int f)
            {
                h.Add(((long)f << 32) | (uint)no); int i = h.Count - 1;
                while (i > 0 && h[(i - 1) / 2] > h[i]) { var t = h[i]; h[i] = h[(i - 1) / 2]; h[(i - 1) / 2] = t; i = (i - 1) / 2; }
            }
            public int Tirar()
            {
                long r = h[0]; h[0] = h[h.Count - 1]; h.RemoveAt(h.Count - 1); int i = 0;
                while (true)
                {
                    int l = 2 * i + 1, k = i;
                    if (l < h.Count && h[l] < h[k]) k = l;
                    if (l + 1 < h.Count && h[l + 1] < h[k]) k = l + 1;
                    if (k == i) break; var t = h[i]; h[i] = h[k]; h[k] = t; i = k;
                }
                return (int)(r & 0xffffffff);
            }
        }
        public Pt Sorteia(Random r)
        {
            for (int i = 0; i < 20000; i++) { int x = r.Next(W), y = r.Next(H); if (Anda(x, y)) return new Pt(x, y); }
            throw new Exception("Mapa sem lugar para andar: " + Nome);
        }
    }

    public static class Dados
    {
        public static string Pasta;
        public static Dictionary<int, string> Itens = new Dictionary<int, string>();
        public static Dictionary<int, int> Pesos = new Dictionary<int, int>();
        public static SortedDictionary<int, string> Monstros = new SortedDictionary<int, string>();
        public static SortedDictionary<int, string> Skills = new SortedDictionary<int, string>();
        public static SortedDictionary<string, string> Mapas = new SortedDictionary<string, string>(StringComparer.Ordinal);
        public static Dictionary<string, List<Portal>> Portais = new Dictionary<string, List<Portal>>();
        public static Dictionary<int, int> Tamanhos = new Dictionary<int, int>();
        static Dictionary<string, Mapa> cache = new Dictionary<string, Mapa>();

        static IEnumerable<string> Linhas(string arq)
        {
            return File.ReadAllLines(Path.Combine(Pasta, arq), Encoding.UTF8).Select(l => l.Trim('\uFEFF').Trim())
                .Where(l => l.Length > 0 && l[0] != '#');
        }
        public static void Carregar(string pasta)
        {
            Pasta = pasta; int n;
            foreach (var l in Linhas("recvpackets.txt"))
            {
                var p = l.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries); int id;
                if (p.Length > 1 && int.TryParse(p[0], NumberStyles.HexNumber, null, out id) && int.TryParse(p[1], out n)) Tamanhos[id] = n;
            }
            foreach (var l in Linhas("items.txt")) { var p = l.Split('#'); if (p.Length > 1 && int.TryParse(p[0], out n)) Itens[n] = p[1]; }
            foreach (var l in Linhas("item_weights.txt"))
            {
                var p = l.Split(' '); int w;
                if (p.Length > 1 && int.TryParse(p[0], out n) && int.TryParse(p[1], out w)) Pesos[n] = w;
            }
            foreach (var l in Linhas("monsters_table.txt")) { var p = l.Split('\t'); if (p.Length > 3 && int.TryParse(p[0], out n)) Monstros[n] = p[1]; }
            var nomes = new Dictionary<string, string>();
            foreach (var l in Linhas("skillnametable.txt")) { var p = l.Split('#'); if (p.Length > 1) nomes[p[0]] = p[1]; }
            foreach (var l in Linhas("SKILL_id_handle.txt"))
            {
                var p = l.Split(' '); string nm;
                if (p.Length > 1 && int.TryParse(p[0], out n)) Skills[n] = nomes.TryGetValue(p[1], out nm) && nm != "" ? nm : p[1];
            }
            var tit = new Dictionary<string, string>();
            foreach (var l in Linhas("maps.txt")) { var p = l.Split('#'); if (p.Length > 1) tit[p[0].Replace(".rsw", "")] = p[1]; }
            foreach (var f in Directory.GetFiles(Path.Combine(pasta, "mapas"), "*.fld2.gz"))
            {
                var k = Path.GetFileName(f).Replace(".fld2.gz", ""); string t; Mapas[k] = tit.TryGetValue(k, out t) ? t : "";
            }
            foreach (var l in Linhas("portals.txt"))
            {
                var p = l.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries); int a, b, c, d;
                // 6 campos = portal comum; com mais campos e NPC ou tem custo, entao fica de fora
                if (p.Length != 6 || !int.TryParse(p[1], out a) || !int.TryParse(p[2], out b) || !int.TryParse(p[4], out c) || !int.TryParse(p[5], out d)) continue;
                List<Portal> q; if (!Portais.TryGetValue(p[0], out q)) Portais[p[0]] = q = new List<Portal>();
                q.Add(new Portal { De = p[0], Para = p[3], Entrada = new Pt(a, b), Saida = new Pt(c, d) });
            }
        }
        public static Mapa AbrirMapa(string nome)
        {
            lock (cache)
            {
                Mapa m; if (cache.TryGetValue(nome, out m)) return m;
                var arq = Path.Combine(Pasta, "mapas", nome + ".fld2.gz");
                if (!File.Exists(arq)) return null;
                using (var gz = new GZipStream(File.OpenRead(arq), CompressionMode.Decompress))
                using (var ms = new MemoryStream()) { gz.CopyTo(ms); m = new Mapa(nome, ms.ToArray()); }
                return cache[nome] = m;
            }
        }
        // Primeiro portal da rota mais curta entre dois mapas, comecando pelos que da para alcancar.
        public static Portal Rota(string de, string para, Pt pos)
        {
            var m = AbrirMapa(de); var visto = new HashSet<string> { de };
            var fila = new Queue<KeyValuePair<string, Portal>>();
            List<Portal> ps; if (m == null || !Portais.TryGetValue(de, out ps)) return null;
            foreach (var p in ps.OrderBy(p => p.Entrada.Dist(pos)))
                if (!visto.Contains(p.Para) && m.Caminho(pos, p.Entrada, 1) != null)
                {
                    if (p.Para == para) return p;
                    visto.Add(p.Para); fila.Enqueue(new KeyValuePair<string, Portal>(p.Para, p));
                }
            while (fila.Count > 0)
            {
                var k = fila.Dequeue(); if (!Portais.TryGetValue(k.Key, out ps)) continue;
                foreach (var p in ps)
                {
                    if (p.Para == para) return k.Value;
                    if (visto.Add(p.Para)) fila.Enqueue(new KeyValuePair<string, Portal>(p.Para, k.Value));
                }
            }
            return null;
        }
        public static string Item(int id) { string s; return Itens.TryGetValue(id, out s) ? s : "Item " + id; }
        public static string Monstro(int id) { string s; return Monstros.TryGetValue(id, out s) ? s : "Monstro " + id; }
        public static string Skill(int id) { string s; return Skills.TryGetValue(id, out s) ? s : "Skill " + id; }
        public static int Peso(int id) { int s; return Pesos.TryGetValue(id, out s) ? s : 10; }
    }

    // Montagem e leitura de mensagens
    public class Msg
    {
        MemoryStream m = new MemoryStream();
        public Msg(int id) { S(id); }
        public Msg B(int v) { m.WriteByte((byte)v); return this; }
        public Msg S(int v) { m.WriteByte((byte)v); m.WriteByte((byte)(v >> 8)); return this; }
        public Msg I(long v) { S((int)(v & 0xffff)); return S((int)((v >> 16) & 0xffff)); }
        public Msg L(long v) { I(v & 0xffffffff); return I((v >> 32) & 0xffffffff); }
        public Msg T(string s, int n) { var b = new byte[n]; var x = Encoding.UTF8.GetBytes(s); Array.Copy(x, b, Math.Min(x.Length, n - 1)); return R(b); }
        public Msg R(byte[] b) { m.Write(b, 0, b.Length); return this; }
        public Msg Z(int n) { return R(new byte[n]); }
        public byte[] Fim() { return m.ToArray(); }
        public byte[] FimVar() { var b = m.ToArray(); b[2] = (byte)b.Length; b[3] = (byte)(b.Length >> 8); return b; }

        public static int U16(byte[] b, int o) { return BitConverter.ToUInt16(b, o); }
        public static int I16(byte[] b, int o) { return BitConverter.ToInt16(b, o); }
        public static uint U32(byte[] b, int o) { return BitConverter.ToUInt32(b, o); }
        public static int I32(byte[] b, int o) { return BitConverter.ToInt32(b, o); }
        public static long I64(byte[] b, int o) { return BitConverter.ToInt64(b, o); }
        public static string Txt(byte[] b, int o, int n)
        {
            int k = 0; while (k < n && o + k < b.Length && b[o + k] != 0) k++;
            return Encoding.UTF8.GetString(b, o, k);
        }
        public static Pt Pos(byte[] b, int o) { return new Pt((b[o] << 2) | (b[o + 1] >> 6), ((b[o + 1] & 0x3f) << 4) | (b[o + 2] >> 4)); }
        public static byte[] Pos(Pt p, int dir) { return new[] { (byte)(p.X >> 2), (byte)((p.X << 6) | ((p.Y >> 4) & 0x3f)), (byte)((p.Y << 4) | (dir & 15)) }; }
        public static byte[] Mov(Pt a, Pt b)
        {
            return new[] { (byte)(a.X >> 2), (byte)((a.X << 6) | ((a.Y >> 4) & 0x3f)), (byte)((a.Y << 4) | ((b.X >> 6) & 15)),
                (byte)((b.X << 2) | ((b.Y >> 8) & 3)), (byte)b.Y, (byte)0x88 };
        }
        public static void Mov(byte[] d, int o, out Pt a, out Pt b)
        {
            a = Pos(d, o); b = new Pt(((d[o + 2] & 15) << 6) | (d[o + 3] >> 2), ((d[o + 3] & 3) << 8) | d[o + 4]);
        }
    }

    // Separa o fluxo de bytes em mensagens completas
    public class Leitor
    {
        byte[] buf = new byte[0];
        public void Por(byte[] d, int n) { var x = new byte[buf.Length + n]; Buffer.BlockCopy(buf, 0, x, 0, buf.Length); Buffer.BlockCopy(d, 0, x, buf.Length, n); buf = x; }
        public byte[] Bruto(int n) { if (buf.Length < n) return null; return Corta(n); }
        byte[] Corta(int n) { var r = new byte[n]; Buffer.BlockCopy(buf, 0, r, 0, n); var x = new byte[buf.Length - n]; Buffer.BlockCopy(buf, n, x, 0, x.Length); buf = x; return r; }
        public byte[] Proxima(Func<int, int> tam)
        {
            if (buf.Length < 2) return null;
            int id = Msg.U16(buf, 0), n = tam(id);
            if (n == 0) throw new Exception("Mensagem desconhecida 0x" + id.ToString("X4") + ". A versão do servidor precisa ser 20211103.");
            if (n < 0) { if (buf.Length < 4) return null; n = Msg.U16(buf, 2); if (n < 4) throw new Exception("Mensagem 0x" + id.ToString("X4") + " com tamanho inválido."); }
            return buf.Length < n ? null : Corta(n);
        }
    }
}
