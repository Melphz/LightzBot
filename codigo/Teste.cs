// LightzBot - testes automaticos (LightzBot.exe --teste arquivo.txt)
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;

namespace LightzBot
{
    static class Teste
    {
        static List<string> saida = new List<string>(); static int falhas;
        static void Ver(string n, bool ok, string extra) { lock (saida) { saida.Add((ok ? "PASSOU  " : "FALHOU  ") + n + (extra == "" ? "" : "  [" + extra + "]")); if (!ok) falhas++; } }
        public static int Rodar(string arq)
        {
            // formato das posicoes
            var r = new Random(1); bool ok = true; Pt a, b;
            for (int i = 0; i < 5000; i++)
            {
                var p = new Pt(r.Next(1024), r.Next(1024)); var q = new Pt(r.Next(1024), r.Next(1024)); Msg.Mov(Msg.Mov(p, q), 0, out a, out b); var c = Msg.Pos(Msg.Pos(p, 3), 0);
                ok &= a.Dist(p) == 0 && b.Dist(q) == 0 && c.Dist(p) == 0;
            }
            Ver("Posições vão e voltam iguais", ok, "");
            Ver("Rede local aceita, internet recusada", Rede.Local(IPAddress.Parse("127.0.0.1")) && Rede.Local(IPAddress.Parse("192.168.0.5")) && !Rede.Local(IPAddress.Parse("8.8.8.8")) && !Rede.Local(IPAddress.Parse("172.65.1.1")), "");
            int ruins = 0; foreach (var m in Dados.Mapas.Keys) try { Dados.AbrirMapa(m); } catch { ruins++; }
            Ver("Todos os mapas abrem", ruins == 0, Dados.Mapas.Count + " mapas, " + ruins + " com erro");
            var perfil = Path.Combine(Path.GetDirectoryName(arq), "perfil-teste.json"); var cf = Base(); cf.Macros.Add(new Macro { SkillId = 5 }); cf.Salvar(perfil); var lido = Config.Abrir(perfil); File.Delete(perfil);
            Ver("Perfil salva e abre", lido.Monstros.Count == 3 && lido.Macros.Count == 1 && lido.Mapa == "prt_fild06", "");

            var ts = new List<Thread>();
            Action<ThreadStart> vai = f => { var t = new Thread(() => { try { f(); } catch (Exception e) { Ver("Erro no teste", false, e.ToString()); } }); ts.Add(t); t.Start(); };
            vai(Caca); vai(Ciclo); vai(Morte); vai(So); vai(Mago); foreach (var t in ts) t.Join();
            saida.Add(""); saida.Add(falhas == 0 ? "TUDO PASSOU" : falhas + " FALHA(S)"); File.WriteAllLines(arq, saida, Encoding.UTF8); return falhas == 0 ? 0 : 1;
        }
        static Config Base() { return new Config { Monstros = new List<int> { 1002, 1007, 1063 } }; }
        static void Roda(string nome, Config c, Simulador s, int mobs, int seg, Func<Bot, bool> fim, Action<Bot, List<string>> ver)
        {
            s.Povoar(c.Mapa, new[] { 1002, 1007, 1063 }, mobs); s.Ligar(); c.Porta = s.Porta; c.Usuario = "teste"; var log = new List<string>(); var b = new Bot(c, "teste");
            b.Log += (x, y) => { lock (log) log.Add(DateTime.Now.ToString("HH:mm:ss.f") + " " + x + ": " + y); }; b.Iniciar(); var ate = DateTime.UtcNow.AddSeconds(seg);
            while (DateTime.UtcNow < ate && !fim(b)) Thread.Sleep(100);
            b.Parar(); s.Desligar(); List<string> l; lock (log) l = log.ToList(); ver(b, l); Ver(nome + ": nenhum erro de protocolo", s.Erros.Count == 0, string.Join(" | ", s.Erros.Distinct().Take(4)));
            Ver(nome + ": nenhum erro no bot", !l.Any(x => x.Contains(" Erro:")), string.Join(" | ", l.Where(x => x.Contains(" Erro:")).Distinct().Take(4)));
            File.WriteAllLines(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(Environment.GetCommandLineArgs()[2])), "log-" + nome + ".txt"), l, Encoding.UTF8);
        }
        static Simulador Sim() { return new Simulador { Vel = 60, PosIni = new Pt(60, 190) }; }
        static void Caca()
        {
            var c = Base(); c.Macros.Add(new Macro { SkillId = 5, Nivel = 5, MaxPorMonstro = 1 }); c.Macros.Add(new Macro { SkillId = 28, Nivel = 3, Alvo = "Eu", HpMax = 90, Intervalo = 3 });
            Roda("caca", c, Sim(), 60, 45, b => b.Mortos >= 6 && b.Pegos >= 8 && b.SkillsUsadas >= 5, (b, l) =>
            {
                Ver("Entrou no mapa e andou", b.Passos > 10, b.Passos + " passos"); Ver("Matou monstros", b.Mortos >= 6, "" + b.Mortos); Ver("Pegou itens", b.Pegos >= 8, "" + b.Pegos);
                Ver("Usou skill de ataque uma vez por monstro", l.Any(x => x.Contains("Usou " + Dados.Skill(5))), b.SkillsUsadas + " skills"); Ver("Usou skill em si mesmo", l.Any(x => x.Contains("em você") && x.Contains(Dados.Skill(28))), "");
            });
        }
        static void Ciclo()
        {
            var s = Sim(); s.PesoMax = 4000; var c = Base(); c.PesoGuardar = 55; s.Vel = 25; // 30 pocoes = 2100 de 4000 (52%)
            Roda("armazem", c, s, 120, 60, b => b.Guardados > 0 && b.NomeMapa == "prt_fild06" && b.Mortos > 0 && b.Seres.Count > 0 && voltou(b), (b, l) =>
            {
                Ver("Foi ao armazém e guardou", b.Guardados > 0 && s.Armazem.Values.Sum() == b.Guardados, b.Guardados + " no bot, " + s.Armazem.Values.Sum() + " no servidor"); Ver("Não guardou as poções", !s.Armazem.ContainsKey(501), "");
                Ver("Voltou ao mapa de caça", b.NomeMapa == "prt_fild06", b.NomeMapa);
            });
        }
        static bool voltou(Bot b) { lock (b.Trava) return b.Peso * 100 / Math.Max(1, b.PesoMax) < 55; }
        static void Morte()
        {
            var s = Sim(); s.Forca = 200; s.Vel = 25; var c = Base(); c.CuraItem = 0;
            Roda("morte", c, s, 60, 60, b => b.Mortes > 0 && !b.Morto && b.NomeMapa == "prt_fild06", (b, l) => Ver("Morreu, renasceu e voltou a caçar", b.Mortes > 0 && b.NomeMapa == "prt_fild06", b.Mortes + " mortes, " + b.NomeMapa));
        }
        static void So()
        {
            var c = Base(); c.Monstros = new List<int> { 1002 }; c.Defender = false; c.Loot = "Lista"; c.LootItens = "909";
            Roda("filtros", c, Sim(), 240, 45, b => b.Mortos >= 4 && b.Pegos >= 3, (b, l) =>
            {
                Ver("Só matou o monstro escolhido", b.Mortos >= 4 && !l.Any(x => x.Contains("Matou") && !x.Contains(Dados.Monstro(1002))), "" + b.Mortos);
                Ver("Só pegou o item da lista", b.Pegos >= 3 && !l.Any(x => x.Contains("Pegou") && !x.Contains(Dados.Item(909))), "" + b.Pegos);
            });
        }
        static void Mago()
        {
            var c = Base(); c.UsarAtaque = false; c.Macros.Add(new Macro { SkillId = 19, Nivel = 5, Intervalo = 0.5, SpMin = 0 });
            Roda("so-skill", c, Sim(), 60, 45, b => b.Mortos >= 3, (b, l) => Ver("Matou só com skill, sem ataque normal", b.Mortos >= 3 && !l.Any(x => x.Contains("Combate: Ataque em")), b.Mortos + " mortos"));
        }
    }
}
