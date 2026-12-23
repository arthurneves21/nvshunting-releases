// WoW de mentira (22/12). NÃO entra no app: o mundo.ps1 compila isto com uma CÓPIA do código do bot em que o relógio, o teclado, o mouse, a tela e a pasta de
// dados foram trocados. O bot de verdade caça num mundo simulado que responde às teclas; o tempo também é simulado (anda só quando todos os fios
// estão dormindo), então uma hora de caçada roda em poucos minutos e a mesma semente dá sempre a mesma caçada.
// O que é medido nas caçadas dele: tempos, custos e danos aproximados (ao_vivo de 21/12). O que é inventado: onde os mobs nascem e quem bate em quem.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace NvsHunting
{
    // ---------- relógio simulado: um fio de cada vez; o tempo só anda quando todos dormem ----------
    static class Relogio
    {
        static readonly DateTime Inicio = new DateTime(2026, 12, 21, 20, 0, 0);
        static long agora, ordem;
        public static DateTime Agora { get { return Inicio.AddTicks(Interlocked.Read(ref agora)); } }
        public static long Ticks { get { return Interlocked.Read(ref agora) + 1; } }
        public static double Seg { get { return Interlocked.Read(ref agora) / 1e7; } }
        public static int Tique { get { return 100000000 + (int)(Interlocked.Read(ref agora) / 10000); } }
        public static Action<double> Passo;   // o mundo anda até este segundo

        public sealed class Fio { public long Ate, Ordem; public Fio Alvo; public bool Fim; public readonly AutoResetEvent Vez = new AutoResetEvent(false); }
        [ThreadStatic] static Fio eu;
        static readonly List<Fio> fila = new List<Fio>();
        static readonly object trava = new object();

        public static void Principal() { eu = new Fio(); }
        public static void Entra(Fio f) { eu = f; f.Vez.WaitOne(); }
        public static void Sai(Fio f) { f.Fim = true; Troca(null); }
        public static void Comeca(Fio f) { lock (trava) { f.Ate = agora; f.Ordem = ++ordem; fila.Add(f); } }
        public static void Dorme(double ms)
        {
            if (eu == null) { System.Threading.Thread.Sleep(1); return; }   // fio de fora do teste
            eu.Ate = agora + Math.Max(1, (long)(ms * 10000)); eu.Alvo = null; Troca(eu);
        }
        public static bool Espera(Fio alvo, int ms)
        {
            if (alvo.Fim || eu == null) return alvo.Fim;
            eu.Ate = ms < 0 ? long.MaxValue : agora + ms * 10000L; eu.Alvo = alvo; Troca(eu);
            return alvo.Fim;
        }
        static void Troca(Fio f)
        {
            Fio p = null;
            lock (trava)
            {
                if (f != null) { f.Ordem = ++ordem; fila.Add(f); }
                long quando = long.MaxValue;
                foreach (var x in fila)
                {
                    long t = x.Alvo != null && x.Alvo.Fim ? agora : x.Ate;
                    if (p == null || t < quando || (t == quando && x.Ordem < p.Ordem)) { p = x; quando = t; }
                }
                if (p != null)
                {
                    fila.Remove(p);
                    if (quando > agora && quando != long.MaxValue) { if (Passo != null) Passo(quando / 1e7); Interlocked.Exchange(ref agora, quando); }
                }
            }
            if (p == f) return;
            if (p != null) p.Vez.Set();
            if (f != null) f.Vez.WaitOne();
        }
    }

    // o código do bot usa estes no lugar dos do .NET (mesmo nome, dentro do namespace dele)
    sealed class Thread
    {
        [ThreadStatic] static Thread atual;
        readonly ThreadStart corpo; readonly Relogio.Fio fio = new Relogio.Fio(); bool comecou;
        public bool IsBackground { get; set; } public string Name { get; set; } public ThreadPriority Priority { get; set; }
        public Thread(ThreadStart f) { corpo = f; }
        Thread() { comecou = true; }
        public static Thread CurrentThread { get { return atual ?? (atual = new Thread()); } }
        public static void Sleep(int ms) { Relogio.Dorme(ms); }
        public static int VolatileRead(ref int v) { return System.Threading.Thread.VolatileRead(ref v); }
        public void SetApartmentState(ApartmentState a) { }
        public bool IsAlive { get { return comecou && !fio.Fim; } }
        public void Join() { Relogio.Espera(fio, -1); }
        public bool Join(int ms) { return Relogio.Espera(fio, ms); }
        public void Start()
        {
            comecou = true;
            var t = new System.Threading.Thread(() =>
            {
                atual = this; Relogio.Entra(fio);
                try { corpo(); }
                catch (Exception e) { Simulador.Quebrou("fio " + Name + ": " + e); }
                finally { Relogio.Sai(fio); }
            }) { IsBackground = true };
            Relogio.Comeca(fio); t.Start();
        }
    }
    sealed class Stopwatch
    {
        public const long Frequency = 10000000;
        long ini = -1, soma;
        public static long GetTimestamp() { return Relogio.Ticks; }
        public static Stopwatch StartNew() { var s = new Stopwatch(); s.Start(); return s; }
        public bool IsRunning { get { return ini >= 0; } }
        public void Start() { if (ini < 0) ini = Relogio.Ticks; }
        public void Stop() { if (ini >= 0) { soma += Relogio.Ticks - ini; ini = -1; } }
        public void Reset() { ini = -1; soma = 0; }
        public TimeSpan Elapsed { get { return TimeSpan.FromTicks(soma + (ini >= 0 ? Relogio.Ticks - ini : 0)); } }
        public long ElapsedMilliseconds { get { return (long)Elapsed.TotalMilliseconds; } }
    }

    static class Palco   // por onde o bot fala com o mundo (mesmos nomes dos outros testes)
    {
        public static readonly List<ushort> Teclas = new List<ushort>();
        public static volatile bool NaFrente = true;
        public static Mundo M;
        public static readonly Queue<KeyValuePair<double, Frame>> Ultimas = new Queue<KeyValuePair<double, Frame>>(); public static bool Guarda;   // as últimas telas, para olhar depois de uma falha
        public static Frame Tela()
        {
            Relogio.Dorme(30); if (M == null) return null;   // a cópia da tela deixa o bot parado uns 30 ms
            var f = M.Pinta(); if (Guarda) { Ultimas.Enqueue(new KeyValuePair<double, Frame>(M.T, f)); if (Ultimas.Count > 12) Ultimas.Dequeue(); } return f;
        }
        public static void Salva(string nome, int quantas = 99, Rectangle? onde = null) { var r = onde ?? new Rectangle(1440, 836, 480, 230); int i = 0; foreach (var u in Ultimas.Skip(Math.Max(0, Ultimas.Count - quantas))) using (var bm = u.Value.Crop(r.X, r.Y, r.Width, r.Height)) bm.Save(nome + "-" + (i++).ToString("00") + "-" + u.Key.ToString("0.00") + ".png"); }
        public static void Tecla(Native.INPUT i)
        {
            if (M == null) return;
            if (i.type == 1) M.Tecla(i.U.ki.wScan | ((i.U.ki.dwFlags & 1) != 0 ? 0x100 : 0), (i.U.ki.dwFlags & 2) != 0);
            else M.Botao(i.U.mi.dwFlags);
        }
        public static void Mouse(int x, int y) { if (M != null) { M.MouseX = x; M.MouseY = y; } }
        public static void Leu() { Relogio.Dorme(25); }   // o leitor de texto do Windows demora uns 25 ms
    }

    sealed class Efeito { public string Tecla; public double Ini, Ate, Prox; public int N; }
    sealed class Fala { public string S; public int Cor; public double T; }   // uma linha do chat e quando entrou
    sealed class Mob
    {
        public string Nome; public double X, Y, CasaX, CasaY, Vida = 1, Dano = 0.035, Fala = 1; public int Exp = 190, VidaTotal = 3000;
        public bool Vivo = true, Loot, Imune, Longe, Alheio, Parado, Fugiu; public double MorreuEm, VoltaEm, ProxGolpe, MedoAte, MedoDir, IndoX, IndoY, IndoAte, ApanhouEm = -99, EstrangeiroEm, PassaEm, PassaAte, TontoEm = -99;
        public int Vitima;   // 0 = ninguém, 1 = eu, 2 = o pet
        public readonly List<Efeito> Efeitos = new List<Efeito>();
        public Efeito Tem(string k) { return Efeitos.FirstOrDefault(e => e.Tecla == k); }
    }

    sealed class Cenario
    {
        public string Nome = "normal"; public double Resistir = 0.04, Dobro = 0.12, SemLoot = 0.17, EuVitima = 0.45, Forte = 0, Estranho = 0, Tonto = 0, Costas = 0, Volta = 330; public int Mobs = 46; public bool Urso;
        public bool SemPedra, SemAlma, BolsaCheia, Foge, Torto, SemFarol, Seco; public int Rochas = 0; public bool Morro, SemRota, SemClique, SemExp, Queda; public double Chega = 0, AtacaCada = 0, Vida0 = 0.95, Mana0 = 0.9, ArmaduraMin = 24; public double PausaCada = 0, Lento = 0, PetFraco = 1; public string Chao = "";
        public static Cenario De(string n)
        {
            var c = new Cenario { Nome = n };
            int ar = n.IndexOf('@'); if (ar > 0) { c.Chao = n.Substring(ar + 1); n = n.Substring(0, ar); }   // "normal@noite" = o mesmo cenário em outro chão (ver Pincel.Chaos)
            foreach (var p in n.Split('+')) c.Poe(p);   // "semrota+perigo" = os dois juntos
            return c;
        }
        void Poe(string n)
        {
            var c = this;
            if (n == "dois") { c.Dobro = 0.6; c.Mobs = 46; }
            else if (n == "lento") c.Lento = 0.6;         // servidor lento: a magia aceita na hora só faz efeito 0,2 a 1 s depois
            else if (n == "foge") c.Foge = true;          // mob que foge com pouca vida e chama os outros
            else if (n == "petfraco") c.PetFraco = 5;     // o pet morre no meio da luta
            else if (n == "torto") c.Torto = true;        // o ícone da Ruína guardado torto, como ficou no PC dele em 22/12 (Regra 88)
            else if (n == "ataca") { c.AtacaCada = 60; c.EuVitima = 0.6; }   // de vez em quando um mob vem até ele (nasce ou passa do lado): é o que o "Só se defender" espera
            else if (n == "chega") { c.Chega = 0.4; c.EuVitima = 0.6; }   // quatro em cada dez vezes outro mob ataca de 0,2 a 1,2 s depois de cada morte, bem na hora do loot
            else if (n == "perigo") { c.Dobro = 0.4; c.EuVitima = 0.8; c.Forte = 0.35; }
            else if (n == "resiste") c.Resistir = 0.3;
            else if (n == "semalma") { c.SemAlma = true; c.SemPedra = true; }
            else if (n == "tonto") { c.Tonto = 0.15; c.Dobro = 0.3; }
            else if (n == "costas") { c.Costas = 0.6; c.EuVitima = 0.8; }
            else if (n == "outros") c.Estranho = 0.35;
            else if (n == "bolsa") c.BolsaCheia = true;
            else if (n == "vazio") { c.Mobs = 8; c.Volta = 900; }
            else if (n == "armadura") c.ArmaduraMin = 3;
            else if (n == "fraco") { c.Vida0 = 0.35; c.Mana0 = 0.15; c.EuVitima = 0.9; }
            else if (n == "pausa") c.PausaCada = 95;
            else if (n == "rochas") { c.Rochas = 32; c.Mobs = 8; c.Volta = 900; }   // pedras no caminho da rota (e pouco mob, para ele andar bastante): tem de pular, contornar ou desistir do ponto
            else if (n == "morro") { c.Rochas = 16; c.Morro = true; c.Mobs = 8; c.Volta = 900; }   // morros de 36 a 50 m no meio do caminho: às vezes não dá para contornar
            else if (n == "semfarol") c.SemFarol = true;  // sem o addon: a posição vem do texto embaixo do minimapa (de 0,1 em 0,1) e a direção, só de andar
            else if (n == "semrota") { c.SemRota = true; c.Mobs = 13; c.Volta = 150; }   // sem rota: caça em volta de onde deu Iniciar e volta sempre para lá
            else if (n == "semclique") c.SemClique = true;   // "Mover por clique" desligado no WoW e no app: o F só pega o corpo que está do lado
            else if (n == "semexp") c.SemExp = true;         // mob que não dá EXP (cinza, ou personagem no nível máximo): só a barra do alvo diz que ele morreu
            else if (n == "queda") c.Queda = true;           // o servidor cai a cada 1,5 a 7 min (às vezes fica minutos fora do ar, trava ou recusa) e a tela do jogo some sozinha uns segundos (Regra 4)
            else if (n == "urso") { c.Urso = true; c.Mobs = 30; }   // mobs de 3.474 a 4.364 de vida, como na Selva Maleva (22/12): luta de uns 30 s e mais tempo com o mob por um fio
            else if (n == "seco") { c.Seco = true; c.Mana0 = 0.05; c.AtacaCada = 45; c.EuVitima = 1; }   // quase sem mana e apanhando: só a varinha e a Pedra de Vida (as mortes de 15/12 20:07 e 18/12 13:40)
            else if (n != "normal") throw new Exception("não conheço o cenário " + n);
        }
    }

    sealed class Mundo
    {
        public const int W = 1920, H = 1080; public const double PorX = 69, PorY = 46;   // metros (jardas) por 1,0 do mapa — Tanaris
        readonly Random sorte; public readonly Cenario Cen; readonly Config cfg; public readonly List<Mob> Mobs = new List<Mob>(); readonly Pincel pin;
        public Action<string> Diz = s => { }; public bool DizTeclas = true;
        double t, ataqueEm, chegaEm = -1; public int Atacaram;   // segundos simulados
        int atrasos;   // golpes que atrasaram a magia atual (no máximo 2)
        // ---------- a queda do servidor (4.79, Regra 4) ----------
        // As telas são os quadros do vídeo dele de 17/12 (queda_*.png, só no PC dele), e o tempo de cada uma também. O servidor fora do ar, a conexão que trava e a recusa são inventados.
        public enum Onde { Mundo, Aviso, Reconectar, Conectando, Lista, Personagens, Carregando, Sumiu, Senha }
        public Onde Fora; double foraDesde, foraAte = -1, quedaEm = -1, servidorAte = -1, caiuEm; public int Quedas, Voltas, Sumicos; public double TempoFora; readonly Dictionary<Onde, Frame> telas = new Dictionary<Onde, Frame>();
        readonly List<double[]> trilha = new List<double[]>();   // por onde passei: o servidor às vezes me devolve uns segundos atrás
        void Vai(Onde o, double dura = -1) { Fora = o; foraDesde = t; foraAte = dura < 0 ? -1 : t + dura; if (DizTeclas) Diz("tela: " + o); }
        void Cai()
        {
            if (Fora == Onde.Mundo)
            {
                caiuEm = t; quedaEm = -1; conj = null; canal = null; varinha = false; fila = null; indo = null; indoLootEm = -1; chegando.Clear(); Menu = false;
                if (sorte.NextDouble() < 0.25) { Sumicos++; Vai(Onde.Sumiu, Sorteio(0.5, 14)); return; }
                Quedas++; servidorAte = sorte.NextDouble() < 0.3 ? t + Sorteio(60, 900) : t; Vai(Onde.Aviso); return;
            }
            if (foraAte < 0 || t < foraAte) return;
            if (Fora == Onde.Conectando) { if (t < servidorAte || sorte.NextDouble() < 0.1) { Conte("o servidor recusou"); Vai(Onde.Aviso); } else if (sorte.NextDouble() < 0.06) { Conte("a lista travou"); Vai(Onde.Lista); } else Vai(Onde.Lista, 1.8); }
            else if (Fora == Onde.Lista) Vai(Onde.Personagens);
            else if (Fora == Onde.Carregando && sorte.NextDouble() < 0.1) { Conte("caiu ao entrar no mundo"); Vai(Onde.Aviso); }
            else
            {
                bool queda = Fora != Onde.Sumiu; Vai(Onde.Mundo); quedaEm = t + Sorteio(90, 420);
                if (!queda) return;
                Voltas++; TempoFora += t - caiuEm; ParadoDesde = UltimoFeito = t; Alvo = UltimoAlvo = null; PetAlvo = null; brigaAte = -1; Sentado = false; Vida = Math.Min(1, Vida + 0.0039 * (t - caiuEm)); Mana = Math.Min(1, Mana + 0.0046 * (t - caiuEm));
                foreach (var m in Mobs) { m.Loot = false; m.Efeitos.Clear(); m.MedoAte = -1; if (m.Vivo && m.Vitima != 0) { m.Vitima = 0; m.Vida = 1; m.X = m.CasaX; m.Y = m.CasaY; } }
                if (trilha.Count > 0) { var p = trilha[Math.Max(0, trilha.Count - 1 - sorte.Next(12))]; X = p[0]; Y = p[1]; PetX = X - 3; PetY = Y; trilha.Clear(); }
            }
        }
        void CliqueFora()
        {
            Func<int, int, int, int, bool> em = (cx, cy, w, h) => Math.Abs(MouseX - cx) <= w / 2 && Math.Abs(MouseY - cy) <= h / 2;
            if (Fora == Onde.Aviso && em(960, 574, 224, 26)) Vai(Onde.Reconectar);
            else if (Fora == Onde.Reconectar && em(960, 540, 240, 56)) { bool trava = sorte.NextDouble() < 0.1; if (trava) Conte("a conexão travou"); Vai(Onde.Conectando, trava ? -1 : Sorteio(2, 9)); }
            else if (Fora == Onde.Conectando && em(960, 561, 224, 26)) { Conte("cancelou a conexão"); Vai(Onde.Reconectar); }
            else if (Fora == Onde.Lista && em(104, 1048, 170, 28)) { Conte("voltou da lista"); Vai(Onde.Reconectar); }
            else if (Fora == Onde.Personagens && em(960, 1001, 220, 42)) Vai(Onde.Carregando, Sorteio(6, 16));
            else { Conte("!! clique errado na tela " + Fora + " em " + MouseX + "," + MouseY); if (Fora == Onde.Reconectar && em(960, 640, 196, 28)) Vai(Onde.Senha); }
        }
        void TeclaFora(string k)
        {
            Conte((t - caiuEm < 0.7 ? "tecla no instante da queda: " : "!! tecla na tela " + Fora + ": ") + k);
            if (k == "TAB" && Fora == Onde.Reconectar) Vai(Onde.Senha); else if (k == "ESC" && Fora == Onde.Aviso) Vai(Onde.Reconectar); else if (k == "ESC" && Fora == Onde.Personagens) Vai(Onde.Reconectar);
        }
        // eu
        public double X, Y, Dir, Vida, Mana; public bool Sentado, Morto; public int Almas = 9, Pedra = 1, MortosPorMim, LootPego, LootHavia; public double Andei, Girei, Exp = 0.40, ExpGanho;
        public Mob Alvo, UltimoAlvo; double pedraAte = -1, armaduraAte, segundoBuff = 900, gcdAte = -1, gcdTot = 1.5, golpeEm = -99, brigaAte = -1, regenEm, presoAte = -1, tontoAte = -1; string tontoTexto; bool travaTiro;
        string conj; double conjIni, conjFim; string canal; double canalIni, canalFim, canalProx; bool varinha; double tiroEm; string fila; double filaAte; double uivoAte = -1;
        readonly List<KeyValuePair<double, Action>> chegando = new List<KeyValuePair<double, Action>>();   // servidor lento: o que ainda não chegou
        Mob indo; double indoLootEm = -1; Mob falhouLoot; double puloAte = -1; public bool Menu; bool camTorta;
        // pet
        public bool Pet = true; public double PetVida = 1, PetX, PetY, PetGolpe; public Mob PetAlvo; bool petSegue;
        // tela
        public readonly List<int> UltimosExp = new List<int>(); public readonly List<double> UltimosExpEm = new List<double>();   // um por mob que morreu, e quando
        string erro = ""; double erroAte = -1; int expFlut; double expFlutEm = -99; public readonly List<Fala> Chat = new List<Fala>();
        public int MouseX, MouseY; readonly HashSet<int> seguras = new HashSet<int>(); readonly Dictionary<int, string> nomes = new Dictionary<int, string>();
        public readonly Dictionary<string, int> Conta = new Dictionary<string, int>(); public double ParadoDesde, UltimoFeito;
        readonly List<MapPos> rota;

        public Mundo(Config c, Cenario cen, int semente, List<MapPos> rota, string quadros)
        {
            cfg = c; Cen = cen; sorte = new Random(semente); this.rota = rota; pin = new Pincel(quadros, cen.Chao);
            foreach (var k in "0 1 2 3 4 5 6 7 8 9 - = A B C D E F G H I J K L M N O P Q R S T U V W X Y Z TAB ESC SPACE SHIFT CTRL ALT F1 F2 F3 F4 F5 F6 F7 F8 F9 F10 F11 F12 NUM0 NUM1 NUM2 NUM3 NUM4 NUM5 NUM6 NUM7 NUM8 NUM9 UP DOWN LEFT RIGHT".Split(' '))
            { int s = Input.Scan(k); if (s != 0) nomes[(s & 0xFF) | ((s & 0x8000) != 0 ? 0x100 : 0)] = k; }
            Vida = cen.Vida0; Mana = cen.Mana0; armaduraAte = cen.ArmaduraMin * 60; if (cen.SemPedra) Pedra = 0; if (cen.SemAlma) Almas = 0; if (string.IsNullOrEmpty(c.KeyStone)) Pedra = 0; if (string.IsNullOrEmpty(c.KeyPet)) Pet = false;   // -Ajuste "KeyPet=": classe sem pet
            X = rota[0].X * PorX + 6; Y = rota[0].Y * PorY + 4; Dir = 1.0; PetX = X - 3; PetY = Y;
            for (int i = 0; i < cen.Rochas; i++)
            {
                var a = rota[i % rota.Count]; var b = rota[(i + 1) % rota.Count]; double u = Sorteio(0.3, 0.7), r = cen.Morro ? Sorteio(18, 25) : Sorteio(2, 12);
                Rochas.Add(new[] { (a.X + (b.X - a.X) * u) * PorX + Sorteio(-2, 2), (a.Y + (b.Y - a.Y) * u) * PorY + Sorteio(-2, 2), r, r < 3.2 ? 1 : 0 });   // as pequenas dá para pular
                if (cen.SemRota) { double an = Sorteio(0, 2 * Math.PI), ra = 60 * Math.Sqrt(sorte.NextDouble()); Rochas[i][0] = X + ra * Math.Cos(an); Rochas[i][1] = Y + ra * Math.Sin(an); }
            }
            Rochas.RemoveAll(p => rota.Any(z => Dist(z.X * PorX, z.Y * PorY, p[0], p[1]) < p[2] + 5) || Dist(X, Y, p[0], p[1]) < p[2] + 5);
            for (int i = 0; i < cen.Mobs; i++) Nasce(new Mob(), true);
            if (cen.Queda)
            {
                quedaEm = Sorteio(60, 200);
                foreach (Onde o in Enum.GetValues(typeof(Onde))) if (o != Onde.Mundo && o != Onde.Senha) using (var bm = new Bitmap(Path.Combine(quadros, "queda_" + (o == Onde.Sumiu ? Onde.Carregando : o).ToString().ToLower() + ".png"))) telas[o] = Frame.FromBitmap(bm, 0, 0);
                telas[Onde.Senha] = telas[Onde.Carregando];
            }
            Linha("Espretareia Escorpídeo morre, você ganha 201 de experiência.", 0); Linha("Você recebe o saque: [Carne Misteriosa]", 1); Linha("Você recebe o saque: [Vesícula de Peçonha Vazia]", 1);
        }
        double Sorteio(double a, double b) { return a + sorte.NextDouble() * (b - a); }
        public void Conte(string k) { int n; Conta.TryGetValue(k, out n); Conta[k] = n + 1; }
        static readonly string[] Tipos = { "Espretareia Escorpídeo", "Observador Silicouro", "Patapústula Raivoso", "Vórtice Soprador" };
        void Nasce(Mob m, bool inicio)
        {
            for (int tent = 0; tent < 60; tent++)
            {
                int i = sorte.Next(rota.Count); var a = rota[i]; var b = rota[(i + 1) % rota.Count]; double u = sorte.NextDouble();
                m.CasaX = (a.X + (b.X - a.X) * u) * PorX + Sorteio(-32, 32); m.CasaY = (a.Y + (b.Y - a.Y) * u) * PorY + Sorteio(-32, 32);
                if (Cen.SemRota) { double an = Sorteio(0, 2 * Math.PI), ra = 48 * Math.Sqrt(sorte.NextDouble()); m.CasaX = rota[0].X * PorX + 6 + ra * Math.Cos(an); m.CasaY = rota[0].Y * PorY + 4 + ra * Math.Sin(an); }
                if (Dist(m.CasaX, m.CasaY, X, Y) > (inicio ? 16 : Cen.SemRota ? 22 : 45)) break;
            }
            m.X = m.CasaX; m.Y = m.CasaY; m.Vida = 1; m.Vivo = true; m.Vitima = 0; m.Loot = false; m.Efeitos.Clear(); m.MedoAte = -1; m.ApanhouEm = -99; m.IndoAte = 0; m.Alheio = false; m.EstrangeiroEm = 0; m.Fugiu = false;
            m.Nome = Tipos[sorte.Next(Tipos.Length)]; m.Exp = sorte.Next(180, 228); bool forte = sorte.NextDouble() < Cen.Forte; m.Dano = Sorteio(0.028, 0.045) * (forte ? 2 : 1); m.Fala = forte ? 1.4 : 1;
            m.VidaTotal = 2600 + 2 * m.Exp;
            if (Cen.Urso) { int u = sorte.Next(5); m.Nome = u == 0 ? "Catador Patavil" : "Espancador Garraivoso"; m.VidaTotal = u == 0 ? 3474 : u < 3 ? 4169 : 4364; m.Exp = u < 3 ? 251 : 275; m.Fala *= m.VidaTotal / 3000.0; m.Dano *= 0.6; }
            if (sorte.NextDouble() < Cen.Estranho) m.EstrangeiroEm = t + Sorteio(5, 400);
            // às vezes nasce junto de outro (os dois brigam juntos)
            if (sorte.NextDouble() < Cen.Dobro) { var o = Mobs.Where(z => z != m && z.Vivo && z.Vitima == 0).OrderBy(z => sorte.Next()).FirstOrDefault(); if (o != null && Dist(o.X, o.Y, X, Y) > 30 && !Mobs.Any(z => z != m && z != o && z.Vivo && Dist(z.X, z.Y, o.X, o.Y) < 14)) { m.CasaX = m.X = o.X + Sorteio(-7, 7); m.CasaY = m.Y = o.Y + Sorteio(-7, 7); } }
            if (!Mobs.Contains(m)) Mobs.Add(m);
        }
        static double Dist(double ax, double ay, double bx, double by) { return Math.Sqrt((ax - bx) * (ax - bx) + (ay - by) * (ay - by)); }
        double AMim(Mob m) { return Dist(m.X, m.Y, X, Y); }
        double Angulo(Mob m) { return Math.Acos(Math.Max(-1, Math.Min(1, ((m.X - X) * -Math.Sin(Dir) + (m.Y - Y) * -Math.Cos(Dir)) / Math.Max(0.01, AMim(m))))) * 180 / Math.PI; }
        bool NaMinhaFrente(Mob m, double min = 0.0) { double fx = -Math.Sin(Dir), fy = -Math.Cos(Dir), d = AMim(m); return d < 0.3 || ((m.X - X) * fx + (m.Y - Y) * fy) / d > min; }
        void Erro(string s) { erro = s; erroAte = t + 2.05; Conte("aviso: " + s); if (DizTeclas) Diz("aviso na tela: " + s); }
        void Linha(string s, int cor) { Chat.Add(new Fala { S = s, Cor = cor, T = t }); if (Chat.Count > 14) Chat.RemoveAt(0); }
        public bool EmBriga { get { return t < brigaAte; } }
        public bool Canalizando { get { return canal != null; } }
        public bool Varinha { get { return varinha; } }
        public bool Conjurando { get { return conj != null; } }
        public double T { get { return t; } }
        public int Batendo { get { return Mobs.Count(m => m.Vivo && m.Vitima != 0 && t > m.MedoAte); } }
        public int EmMim { get { return Mobs.Count(m => m.Vivo && m.Vitima == 1 && t > m.MedoAte); } }
        bool Segura(string k) { return seguras.Any(s => { string n; return nomes.TryGetValue(s, out n) && n == k; }); }
        public bool Andando { get { return Segura("W") || Segura("S") || indo != null; } }

        // ---------- o mundo anda ----------
        public void Avanca(double ate) { while (t < ate - 1e-9) { double dt = Math.Min(0.01, ate - t); t += dt; Um(dt); } }
        void Um(double dt)
        {
            if (Morto) return;
            if (Cen.Queda)
            {
                if (Fora != Onde.Mundo || quedaEm >= 0 && t >= quedaEm) Cai(); if (Fora != Onde.Mundo) return;
                if (trilha.Count == 0 || t - trilha[trilha.Count - 1][2] >= 2) trilha.Add(new[] { X, Y, t });
            }
            if (Cen.AtacaCada > 0 && t >= ataqueEm)
            {
                var v = ataqueEm == 0 || EmBriga ? null : Mobs.Where(z => z.Vivo && z.Vitima == 0 && !z.Alheio && z.EstrangeiroEm <= 0).OrderBy(AMim).FirstOrDefault(); ataqueEm = t + Cen.AtacaCada * Sorteio(0.5, 1.5);
                if (v != null) { double la = Sorteio(0, 2 * Math.PI); v.CasaX = v.X = X + 18 * Math.Cos(la); v.CasaY = v.Y = Y + 18 * Math.Sin(la); Atacaram++; Diz("um mob veio atacar: " + v.Nome); Briga(v, sorte.NextDouble() < Cen.EuVitima ? 1 : 2); }
            }
            if (chegaEm > 0 && t >= chegaEm)
            {
                chegaEm = -1; var v = Mobs.Where(z => z.Vivo && z.Vitima == 0 && !z.Alheio && z.EstrangeiroEm <= 0).OrderBy(AMim).FirstOrDefault();
                if (v != null) { double la = Sorteio(0, 2 * Math.PI); v.CasaX = v.X = X + 6 * Math.Cos(la); v.CasaY = v.Y = Y + 6 * Math.Sin(la); Atacaram++; Diz("outro mob chegou logo depois da morte: " + v.Nome); Briga(v, sorte.NextDouble() < Cen.EuVitima ? 1 : 2); }
            }
            for (int i = 0; i < chegando.Count; i++) if (t >= chegando[i].Key) { var a = chegando[i].Value; chegando.RemoveAt(i--); a(); }
            bool tonto = t < tontoAte;
            // girar e andar
            if (!tonto && !Menu)
            {
                double g = (Segura(cfg.TurnLeftKey) ? 1 : 0) - (Segura(cfg.TurnRightKey) ? 1 : 0);
                if (g != 0) { Dir += g * Math.PI * dt; Girei += g * 180 * dt; Levanta(); indo = null; }
                double an = Segura("W") ? 7 : Segura("S") ? -4.5 : 0;
                if (an != 0) { indo = null; ParaTudo(true); if (t > presoAte) Move(-Math.Sin(Dir) * an * dt, -Math.Cos(Dir) * an * dt, an * dt); }
            }
            if (Dir > 2 * Math.PI) Dir -= 2 * Math.PI; if (Dir < 0) Dir += 2 * Math.PI;
            if (indo != null)
            {
                double d = AMim(indo);
                if (d > 2.6) { double vx = (indo.X - X) / d, vy = (indo.Y - Y) / d; double nd = Math.Atan2(-vx, -vy); double dg = (nd - Dir) * 180 / Math.PI; while (dg > 180) dg -= 360; while (dg < -180) dg += 360; Girei += dg; Dir = nd < 0 ? nd + 2 * Math.PI : nd; ParaTudo(true); Move(vx * 7 * dt, vy * 7 * dt, 7 * dt); }
                else { if (indoLootEm < 0) indoLootEm = t + 0.35 + Cen.Lento * Sorteio(0.4, 1.6); if (t >= indoLootEm) { PegaLoot(indo); indo = null; indoLootEm = -1; } }
            }
            // conjuração e canal
            if (conj != null && t >= conjFim) { var c = conj; conj = null; Terminou(c); }
            if (canal != null)
            {
                if (Alvo == null || !Alvo.Vivo) canal = null;
                else if (t >= canalProx)
                {
                    canalProx += 1; if (canal == "vida") { Fere(Alvo, 0.026, true); Vida = Math.Min(1, Vida + 0.024); } else Fere(Alvo, 0.012, true);
                    if (canal != null && t >= canalFim - 0.02) { if (canal == "alma" && Alvo != null && !Alvo.Vivo) { Almas++; Linha("Você cria: [Estilhaço de Alma].", 1); } canal = null; }
                }
            }
            if (fila != null && t >= gcdAte && conj == null) { var k = fila; fila = null; if (t < filaAte) Magia(k); }
            // varinha
            if (varinha)
            {
                if (Alvo == null || !Alvo.Vivo) varinha = false;
                else if (t >= tiroEm)
                {
                    if (AMim(Alvo) > 30) { varinha = false; Erro("Fora de alcance."); }
                    else if (!NaMinhaFrente(Alvo)) { varinha = false; Erro("O alvo precisa estar à sua frente."); }
                    // medido nos botões dele (22/12): um tiro a cada 1,82 s, e ele trava todas as magias e a pedra por 1,1 s
                    else if (t < gcdAte) tiroEm = gcdAte + 0.5;
                    else { tiroEm = t + 1.82; gcdAte = t + 1.1; gcdTot = 1.1; travaTiro = true; if (sorte.NextDouble() > Cen.Resistir) Fere(Alvo, 0.041, true); }
                }
            }
            // mobs
            foreach (var m in Mobs)
            {
                if (!m.Vivo) { if (t >= m.VoltaEm) Nasce(m, false); continue; }
                Bicho(m, dt);
            }
            Sucubo(dt);
            if (regenEm <= t)
            {
                regenEm = t + 1; bool b = EmBriga;
                if (!b) { Vida = Math.Min(1, Vida + (Sentado ? 0.0049 : 0.0039)); if (Pet) PetVida = Math.Min(1, PetVida + 0.02); }
                Mana = Math.Min(1, Mana + (b ? 0.0025 : 0.0046) * (Cen.Seco ? 0.15 : 1));
            }
            if (Vida <= 0 && !Morto) { Morto = true; varinha = false; conj = null; canal = null; indo = null; Vida = 0; Mana = 0; Diz("MORRI com " + EmMim + " mob(s) em mim"); }
            if (Andando || EmBriga || Sentado || conj != null || canal != null) ParadoDesde = t;
        }
        // {x, y, raio, dá para pular}: andando de frente ele para na rocha; de lado, escorrega em volta dela, como no jogo
        public readonly List<double[]> Rochas = new List<double[]>(); public double Travado; double travadoAte; public int Batidas;
        void Move(double dx, double dy, double an)
        {
            double passo = Math.Sqrt(dx * dx + dy * dy);
            foreach (var p in Rochas)
            {
                if (p[3] > 0 && t < puloAte) continue;
                double d = Dist(X, Y, p[0], p[1]); if (Dist(X + dx, Y + dy, p[0], p[1]) >= p[2] || d < 0.01 || d < p[2] - 0.6) continue;
                double rx = (X - p[0]) / d, ry = (Y - p[1]) / d, dentro = -(dx * rx + dy * ry), lado = -dx * ry + dy * rx; if (dentro <= 0) continue;
                if (t > travadoAte) { Batidas++; Conte("bateu numa rocha"); if (DizTeclas) Diz("bati numa rocha de " + (2 * p[2]).ToString("0") + " m" + (p[3] > 0 ? " (dá para pular)" : "")); } travadoAte = t + 3; Travado += passo / 7;
                if (dentro > passo * 0.82) { dx = dy = an = 0; } else { dx = -ry * lado; dy = rx * lado; an *= Math.Abs(lado) / Math.Max(1e-9, passo); }
            }
            X += dx; Y += dy; Andei += an; Levanta();
        }
        // os ícones em cima do mob e quanto do tempo de cada um já passou (o do Drenar Vida aparece enquanto ele canaliza)
        public List<KeyValuePair<string, double>> Icones()
        {
            var l = Alvo.Efeitos.Select(e => new KeyValuePair<string, double>(e.Tecla, (t - e.Ini) / (e.Ate - e.Ini))).ToList();
            if (canal == "vida") l.Add(new KeyValuePair<string, double>("dreno", (t - canalIni) / Math.Max(0.1, canalFim - canalIni)));
            return l;
        }
        void Levanta() { Sentado = false; }
        void ParaTudo(bool andando)
        {
            if (conj != null) { conj = null; Conte("conjuração cortada por andar"); gcdAte = Math.Min(gcdAte, t); }
            if (canal != null) { canal = null; Conte("canal cortado por andar"); }
            if (andando && varinha) { varinha = false; Conte("varinha cortada por andar"); }
        }
        void EntraEmBriga() { brigaAte = t + 5.5; }
        void Bicho(Mob m, double dt)
        {
            foreach (var e in m.Efeitos.ToArray())
            {
                if (t >= e.Ate) { m.Efeitos.Remove(e); continue; }
                if (e.Prox > 0 && t >= e.Prox)
                {
                    e.N++;
                    if (e.Tecla == "4") { e.Prox += 3; Fere(m, 0.030, false); }
                    else { e.Prox += 2; Fere(m, e.N <= 4 ? 0.010 : e.N <= 8 ? 0.020 : 0.030, false); }
                    if (!m.Vivo) return;
                }
            }
            // outro jogador matando este mob
            if (m.EstrangeiroEm > 0 && t > m.EstrangeiroEm && m.Vitima == 0) { m.Alheio = true; m.Vida -= 0.05 * dt; if (m.Vida <= 0) { m.Vivo = false; m.Loot = false; m.MorreuEm = t; m.VoltaEm = t + Cen.Volta; if (Alvo == m) { } } return; }
            if (t < m.MedoAte)
            {
                Anda(m, Math.Cos(m.MedoDir), Math.Sin(m.MedoDir), (m.Fugiu ? 5 : 7) * dt);
                if (m.Fugiu) foreach (var o in Mobs) if (o != m && o.Vivo && o.Vitima == 0 && Dist(o.X, o.Y, m.X, m.Y) < 8) { Conte("mob fugindo chamou outro"); Briga(o, sorte.NextDouble() < Cen.EuVitima ? 1 : 2); }
                return;
            }
            double eu = AMim(m), pt = Pet ? Dist(m.X, m.Y, PetX, PetY) : 999;
            if (m.Vitima == 0)
            {
                if (Vida > 0 && (eu < 11 || pt < 9)) { Briga(m, eu < 11 ? 1 : 2); foreach (var o in Mobs) if (o != m && o.Vivo && o.Vitima == 0 && Dist(o.X, o.Y, m.X, m.Y) < 8) Briga(o, sorte.NextDouble() < Cen.EuVitima ? 1 : 2); }
                else if (t >= m.IndoAte) { m.IndoAte = t + Sorteio(3, 12); m.Parado = sorte.NextDouble() < 0.55; m.IndoX = m.CasaX + Sorteio(-8, 8); m.IndoY = m.CasaY + Sorteio(-8, 8); }
                else if (!m.Parado) { double d = Dist(m.X, m.Y, m.IndoX, m.IndoY); if (d > 0.4) Anda(m, (m.IndoX - m.X) / d, (m.IndoY - m.Y) / d, 2.2 * dt); }
                return;
            }
            if (m.Vitima == 2 && !Pet) m.Vitima = 1;
            double vx = m.Vitima == 1 ? X : PetX, vy = m.Vitima == 1 ? Y : PetY, dv = Dist(m.X, m.Y, vx, vy);
            if (Dist(m.X, m.Y, m.CasaX, m.CasaY) > 90) { m.Vitima = 0; m.Vida = 1; m.Efeitos.Clear(); m.X = m.CasaX; m.Y = m.CasaY; Conte("mob desistiu e voltou"); return; }
            if (Cen.Costas > 0 && m.Vitima == 1 && dv <= 2.2 && t >= m.PassaEm)   // chegou em mim: às vezes passa direto e para nas minhas costas, ou do lado
            {
                m.PassaEm = t + 9;
                if (sorte.NextDouble() < Cen.Costas) { double a = Math.PI + Sorteio(-1.4, 1.4), fx = -Math.Sin(Dir), fy = -Math.Cos(Dir); m.IndoX = X + 1.8 * (fx * Math.Cos(a) - fy * Math.Sin(a)); m.IndoY = Y + 1.8 * (fy * Math.Cos(a) + fx * Math.Sin(a)); m.PassaAte = t + 1; Conte("mob passou para as minhas costas"); }
            }
            if (t < m.PassaAte) { double di = Dist(m.X, m.Y, m.IndoX, m.IndoY); if (di > 0.2) Anda(m, (m.IndoX - m.X) / di, (m.IndoY - m.Y) / di, 7.4 * dt); }
            else if (m != Alvo && dv <= 2.4 && dv > 0.3)   // dois mobs batendo no mesmo lugar abrem para os lados (nas fotos dele as plaquinhas ficam ~90 px uma da outra); no mesmo ponto, o bot só veria uma
            {
                var junto = Mobs.Where(z => z != m && z.Vivo && z.Vitima == m.Vitima && t > z.MedoAte && Dist(z.X, z.Y, m.X, m.Y) < 1.6).OrderBy(z => Dist(z.X, z.Y, m.X, m.Y)).FirstOrDefault();
                if (junto != null) { double tx = -(m.Y - vy) / dv, ty = (m.X - vx) / dv, la = tx * (m.X - junto.X) + ty * (m.Y - junto.Y); if (Math.Abs(la) < 0.05) la = Mobs.IndexOf(m) - Mobs.IndexOf(junto); Anda(m, tx * Math.Sign(la), ty * Math.Sign(la), 2.5 * dt); }
            }
            if (dv > 2.2) Anda(m, (vx - m.X) / dv, (vy - m.Y) / dv, 7.4 * dt);
            else if (t >= m.ProxGolpe)
            {
                m.ProxGolpe = t + 2; EntraEmBriga();
                if (sorte.NextDouble() < 0.12) return;   // errou
                if (m.Vitima == 1)
                {
                    Vida -= m.Dano * Sorteio(0.7, 1.3); golpeEm = t; Levanta();
                    if (conj != null && atrasos < 2) { atrasos++; conjFim += 0.4; } if (canal != null && atrasos < 2) { atrasos++; canalFim -= 0.5; }
                    if (sorte.NextDouble() < Cen.Tonto && t > m.TontoEm) { m.TontoEm = t + 18; tontoAte = t + 6; tontoTexto = "Atordoado"; ParaTudo(true); Conte("me atordoaram"); }   // 6 s, como o "Observador Silicouro" dele
                }
                else { PetVida -= m.Dano * 0.55 * Cen.PetFraco * Sorteio(0.7, 1.3); if (PetVida <= 0) { Pet = false; PetVida = 0; PetAlvo = null; Diz("o pet morreu"); Conte("pet morreu"); } }
            }
        }
        void Anda(Mob m, double vx, double vy, double d) { m.X += vx * d; m.Y += vy * d; }
        void Briga(Mob m, int vitima)
        {
            if (m.Vitima != 0) return;
            m.Vitima = vitima == 2 && !Pet ? 1 : vitima; m.ProxGolpe = t + Sorteio(0.2, 1.2); EntraEmBriga(); if (PetAlvo == null && Pet && !petSegue) PetAlvo = m;
            if (Mobs.Count(z => z.Vivo && z.Vitima != 0) == 2) Diz("2º mob entrou na briga: " + m.Nome + (m.Vitima == 1 ? " em mim" : " no pet"));
        }
        void Sucubo(double dt)
        {
            if (!Pet) return;
            if (PetAlvo != null && !PetAlvo.Vivo) PetAlvo = Mobs.FirstOrDefault(m => m.Vivo && m.Vitima != 0 && t > m.MedoAte);
            double ax = X + 3 * Math.Cos(Dir), ay = Y - 3 * Math.Sin(Dir), folga = 1.5;
            if (PetAlvo != null) { ax = PetAlvo.X; ay = PetAlvo.Y; folga = 2; }
            double d = Dist(PetX, PetY, ax, ay);
            if (d > 60) { PetX = ax; PetY = ay; } else if (d > folga) { PetX += (ax - PetX) / d * 8.5 * dt; PetY += (ay - PetY) / d * 8.5 * dt; }
            else if (PetAlvo != null && t >= PetGolpe) { PetGolpe = t + 2; Fere(PetAlvo, 0.034, false); if (PetAlvo != null && PetAlvo.Vivo && PetAlvo.Vitima == 0) Briga(PetAlvo, 2); }
        }
        void Fere(Mob m, double q, bool eu)
        {
            if (m == null || !m.Vivo) return;
            m.Vida -= q / m.Fala; m.ApanhouEm = t; UltimoFeito = t; EntraEmBriga(); if (m.Vitima == 0) Briga(m, sorte.NextDouble() < Cen.EuVitima ? 1 : 2);
            if (m.Vida > 0)
            {
                if (Cen.Foge && !m.Fugiu && m.Vida < 0.2 && t > m.MedoAte) { m.Fugiu = true; if (sorte.NextDouble() < 0.7) { m.MedoAte = t + Sorteio(4, 7); m.MedoDir = Math.Atan2(m.Y - Y, m.X - X) + Sorteio(-0.6, 0.6); Conte("mob fugiu"); Diz(m.Nome + " tenta fugir"); } }
                return;
            }
            m.Vida = 0; m.Vivo = false; m.MorreuEm = t; m.VoltaEm = t + Cen.Volta * Sorteio(0.8, 1.2); m.Efeitos.Clear(); m.Vitima = 0;
            if (m == Alvo) { varinha = false; if (canal == "alma") { Almas = Math.Min(16, Almas + 1); Linha("Você cria: [Estilhaço de Alma].", 1); } canal = null; if (conj == "medo") conj = null; }
            if (PetAlvo == m) PetAlvo = Mobs.FirstOrDefault(z => z.Vivo && z.Vitima != 0 && t > z.MedoAte);
            if (m.Alheio) { Diz(m.Nome + " morreu (de outro jogador)"); return; }
            if (Cen.Chega > 0 && sorte.NextDouble() < Cen.Chega) chegaEm = t + Sorteio(0.2, 1.2);
            MortosPorMim++; m.Loot = sorte.NextDouble() >= Cen.SemLoot; if (m.Loot) LootHavia++; if (DizTeclas) Diz(m.Nome + " morreu (+" + m.Exp + ", " + MortosPorMim + "º" + (m == Alvo ? "" : ", não era o alvo") + ")");
            if (Cen.SemExp) m.Exp = 0;
            ExpGanho += m.Exp; Exp += m.Exp / 158000.0; if (Exp >= 1) { Exp -= 1; Diz("subi de nível"); }
            lock (UltimosExp) { UltimosExp.Add(m.Exp); UltimosExpEm.Add(t); }
            if (m.Exp > 0) { expFlut = m.Exp; expFlutEm = t + 0.15; Linha(m.Nome + " morre, você ganha " + m.Exp + " de experiência.", 0); }
            if (Mobs.All(z => !z.Vivo || z.Vitima == 0)) brigaAte = Math.Min(brigaAte, t + Sorteio(0.6, 2.5));
        }
        void PegaLoot(Mob m)
        {
            if (m.Vivo || !m.Loot) { Conte("F num corpo vazio"); return; }
            if (Cen.BolsaCheia && t > 240) { Erro("O inventário está cheio."); return; }
            m.Loot = false; LootPego++;
            if (sorte.NextDouble() < 0.6) Linha("Você saqueia " + sorte.Next(1, 9) + " de Prata, " + sorte.Next(1, 99) + " de Cobre.", 2);
            Linha("Você recebe o saque: [" + new[] { "Carapaça Seca de Escorpídeo", "Carne Misteriosa", "Vesícula de Peçonha Vazia", "Linho Mágico" }[sorte.Next(4)] + "]", 1);
        }

        // ---------- teclado e mouse ----------
        public void Tecla(int s, bool solta)
        {
            if (solta) { seguras.Remove(s); return; }
            bool nova = seguras.Add(s); string n; if (!nomes.TryGetValue(s, out n)) { Conte("tecla desconhecida " + s); return; }
            if (Fora != Onde.Mundo) { TeclaFora(n); return; }
            if (!nova || n == "SHIFT" || n == "CTRL" || n == "ALT") return;
            string k = (Segura("CTRL") ? "CTRL+" : "") + (Segura("ALT") ? "ALT+" : "") + (Segura("SHIFT") ? "SHIFT+" : "") + n;
            if (DizTeclas) Diz("tecla " + k + (Sentado ? " (sentado)" : "") + (Andando ? " (andando)" : ""));
            if (Morto) { Conte("tecla com o personagem morto"); return; }
            if (Menu && k != "ESC") { Conte("tecla com o menu aberto"); return; }
            Aperta(k);
        }
        static bool E(string a, string b) { return !string.IsNullOrEmpty(b) && string.Equals(a, b.Trim().Replace(" ", ""), StringComparison.OrdinalIgnoreCase); }
        void Aperta(string k)
        {
            if (k == "W" || k == "S" || k == "A" || k == "D" || E(k, cfg.TurnLeftKey) || E(k, cfg.TurnRightKey)) return;
            if (k == "ESC") { if (Menu) { Menu = false; return; } if (Alvo != null) { Alvo = null; varinha = false; } else { Menu = true; Conte("abriu o Menu do jogo"); } return; }
            if (k == "SPACE") { puloAte = t + 0.7; Levanta(); return; }
            if (E(k, cfg.KeySit)) { if (!Andando && t > tontoAte) { Sentado = !Sentado; if (EmBriga) Conte("sentou em luta"); } return; }
            if (E(k, cfg.LastTargetKey)) { if (UltimoAlvo != null) { Alvo = UltimoAlvo; } return; }
            if (k == "TAB")
            {
                var p = Mobs.Where(m => m.Vivo && AMim(m) < 40 && NaMinhaFrente(m)).OrderBy(m => (m == Alvo ? 1000 : 0) + AMim(m)).FirstOrDefault();
                if (p != null) Seleciona(p); return;
            }
            if (E(k, cfg.InteractKey))
            {
                Levanta(); if (t < tontoAte) { if (Alvo != null && !Alvo.Vivo) Conte("F no corpo atordoado"); return; }
                if (Cen.SemClique && (Alvo == null || !Alvo.Vivo))
                {
                    var c = Mobs.Where(z => !z.Vivo && (Alvo == null || z == Alvo) && AMim(z) < 5.5 && NaMinhaFrente(z)).OrderBy(z => z.Loot ? 0 : 1).ThenBy(AMim).FirstOrDefault();
                    if (c != null) PegaLoot(c); else Conte("F longe do corpo");
                }
                else if (Alvo != null && !Alvo.Vivo) { if (AMim(Alvo) < 60) { indo = Alvo; indoLootEm = -1; } }
                else if (Alvo != null) { indo = null; Conte("F num mob vivo"); }
                else   // "SoftTargetInteract 3": sem alvo, o corpo com loot mais perto, a até 10 m e quase na frente (±37°)
                {
                    var c = Mobs.Where(z => !z.Vivo && z.Loot && AMim(z) < 10 && NaMinhaFrente(z, 0.8)).OrderBy(AMim).FirstOrDefault();
                    if (c != null) { indo = c; indoLootEm = -1; Conte("F sem alvo achou um corpo"); } else
                    {
                        Conte("F sem alvo e sem corpo na frente"); var q = Mobs.Where(z => !z.Vivo && z.Loot && AMim(z) < 40).OrderBy(AMim).FirstOrDefault();
                        Diz(q == null ? "F sem alvo: nenhum corpo com loot por perto" : "F sem alvo: o corpo com loot mais perto está a " + AMim(q).ToString("0.0", CultureInfo.InvariantCulture) + " m, a " + Angulo(q).ToString("0") + "° de onde eu olho");
                    }
                }
                return;
            }
            if (E(k, cfg.KeyPetAttack)) { if (Pet && Alvo != null && Alvo.Vivo) { PetAlvo = Alvo; petSegue = false; } return; }
            if (E(k, cfg.KeyPetFollow)) { PetAlvo = null; petSegue = true; return; }
            if (E(k, cfg.KeyCamera)) { camTorta = false; return; }
            Magia(k);
        }
        public void Seleciona(Mob m) { if (Alvo != m) { varinha = false; if (canal != null) canal = null; } Alvo = m; if (m != null) UltimoAlvo = m; }
        void Magia(string k)
        {
            string q = k == "1" ? "varinha" : k == "4" || k == "3" || k == "2" ? "debuff" : E(k, cfg.KeyDrainLife) || E(k, cfg.KeyChannel) ? "vida" : E(k, cfg.KeyDrainSoul) ? "alma" : E(k, cfg.KeyMakeStone) ? "criapedra"
                : E(k, cfg.KeyStone) ? "usapedra" : E(k, cfg.KeyPet) ? "pet" : E(k, cfg.BuffKey) ? "armadura" : E(k, cfg.KeyLifeTap) ? "conversao" : E(k, cfg.KeyHowl) ? "uivo" : E(k, cfg.KeyControl) ? "medo"
                : E(k, cfg.KeyPetControl) ? "seducao" : E(k, cfg.KeyCannibalize) ? "canibal" : null;
            if (q == null) { Conte("tecla sem função: " + k); return; }
            if (t < tontoAte) { Erro("Você está atordoado."); return; }
            if (q == "usapedra")   // item: não gasta a espera entre magias
            {
                if (Pedra <= 0) { Erro("Item não encontrado."); return; } if (t < pedraAte) { Erro("O item ainda não está pronto."); return; }
                if (t < gcdAte) { Erro("O item ainda não está pronto."); Conte(travaTiro ? "pedra recusada na trava do tiro" : "pedra recusada na espera entre magias"); return; }
                Pedra--; pedraAte = t + 120; Vida = Math.Min(1, Vida + 0.40); Conte("usou a pedra"); Diz("usei a pedra (vida " + (int)(Vida * 100) + "%)"); return;
            }
            if (q == "varinha" && varinha) { varinha = false; Conte("apertou Atirar com ele ligado (desligou)"); Diz("Atirar DESLIGADO pela tecla"); return; }
            if (conj != null) { Erro("Outra ação está em andamento."); return; }
            if (t < gcdAte) { if (gcdAte - t <= 0.4) { fila = k; filaAte = t + 0.6; return; } Erro("O feitiço ainda não está pronto."); if (travaTiro) Conte("magia recusada na trava do tiro"); return; }
            bool comAlvo = q == "varinha" || q == "debuff" || q == "vida" || q == "alma" || q == "medo" || q == "seducao";
            if (comAlvo)
            {
                if (Alvo == null) { Erro("Você não tem um alvo."); return; }
                if (!Alvo.Vivo) { Erro("Alvo inválido."); return; }
                double al = q == "vida" || q == "medo" ? 20 : 30;
                if (q == "vida") al = 30;
                if (AMim(Alvo) > al) { Erro("Fora de alcance."); return; }
                if (!NaMinhaFrente(Alvo)) { Erro("O alvo precisa estar à sua frente."); return; }
                if (Andando && q != "debuff") { Erro("Não é possível fazer isso em movimento."); return; }
            }
            // medidos nos logs dele, no nível 51 (15 a 22/12): Corrupção 5%, Ruína 4%, Maldição 2%, Armadura 27%, criar a pedra 17%; os outros são palpite
            double custo = k == "4" ? 0.05 : k == "3" ? 0.04 : k == "2" ? 0.025 : q == "vida" ? 0.055 : q == "alma" ? 0.03 : q == "criapedra" ? 0.17 : q == "pet" ? 0.2 : q == "armadura" ? 0.27 : q == "uivo" ? 0.06 : q == "medo" ? 0.05 : 0;
            if (Mana < custo) { Erro("Mana insuficiente."); return; }
            if (q == "uivo" && t < uivoAte) { Erro("O feitiço ainda não está pronto."); return; }
            if (q == "criapedra" && Pedra > 0) { Erro("Você não pode carregar mais itens desse tipo."); return; }
            if ((q == "criapedra" || q == "pet") && Almas <= 0) { Erro("Reagente ausente: Fragmento de Alma"); return; }
            if (q == "canibal") { Erro("Alvo inválido."); return; }
            if (q == "seducao") { Erro("Alvo inválido."); return; }
            Levanta(); if (q != "varinha") { gcdAte = t + 1.5; gcdTot = 1.5; travaTiro = false; }
            if (Cen.Lento <= 0) { Efetua(k, q, custo); return; }
            var quem = comAlvo ? Alvo : null;
            chegando.Add(new KeyValuePair<double, Action>(t + Cen.Lento * Sorteio(0.4, 1.6), () =>
            {
                if (quem != null && !quem.Vivo) { Conte("magia chegou com o mob já morto"); return; }
                var era = Alvo; if (quem != null) Alvo = quem; double espera = gcdAte; Efetua(k, q, custo); gcdAte = espera; if (quem != null && era != quem) { canal = null; varinha = false; Alvo = era; }
            }));
        }
        void Efetua(string k, string q, double custo)   // a magia foi aceita: o que ela faz
        {
            canal = null; atrasos = 0;
            // no jogo dele, depois de uma magia instantânea a varinha continua em metade das vezes (18 de 32 nos registros de 16 a 22/12)
            if (q != "varinha" && varinha) { if (q == "debuff" && sorte.NextDouble() < 0.5) Conte("a varinha seguiu depois da magia"); else { varinha = false; Conte("magia desligou a varinha"); } }
            double tempo = q == "criapedra" ? 3 : q == "pet" ? 6 : q == "medo" ? 1.5 : q == "uivo" ? 1.5 : 0;
            if (q == "varinha") { varinha = true; tiroEm = t + 0.7; Seguro(Alvo); return; }
            if (q == "vida" || q == "alma") { Mana -= custo; canal = q; canalIni = t; canalFim = t + (q == "vida" ? 5 : 15); canalProx = t + 1; if (sorte.NextDouble() < Cen.Resistir) { canal = null; Conte("canal resistido"); } Seguro(Alvo); return; }
            if (tempo > 0) { conj = q + "|" + custo.ToString(CultureInfo.InvariantCulture); conjIni = t; conjFim = t + tempo; if (Andando) { conj = null; Erro("Não é possível fazer isso em movimento."); } return; }
            Mana -= custo; Terminou(q == "debuff" ? "debuff" + k : q);
        }
        void Seguro(Mob m) { if (m != null && m.Vitima == 0) Briga(m, sorte.NextDouble() < Cen.EuVitima ? 1 : 2); if (Pet && PetAlvo == null && !petSegue) PetAlvo = m; petSegue = false; }
        void Terminou(string q)
        {
            int b = q.IndexOf('|'); if (b > 0) { Mana = Math.Max(0, Mana - double.Parse(q.Substring(b + 1), CultureInfo.InvariantCulture)); q = q.Substring(0, b); }
            if (q.StartsWith("debuff"))
            {
                string k = q.Substring(6); var m = Alvo; if (m == null || !m.Vivo) return;
                Seguro(m); petSegue = false;
                if (sorte.NextDouble() < Cen.Resistir) { Conte("debuff resistido"); return; }
                var e = m.Tem(k); if (e != null) { Conte("debuff " + k + " repetido com " + (e.Ate - t > 3 ? "tempo sobrando" : "ele acabando")); } else { e = new Efeito { Tecla = k }; m.Efeitos.Add(e); }
                e.N = 0; e.Ini = t; e.Ate = t + (k == "4" ? 18.05 : k == "3" ? 24.05 : 120); e.Prox = k == "4" ? t + 3 : k == "3" ? t + 2 : 0; return;
            }
            if (q == "criapedra") { Almas--; Pedra = 1; Linha("Você cria: [Pedra de Vida Maior].", 1); Diz("criei a pedra"); }
            else if (q == "pet") { Almas--; Pet = true; PetVida = 1; PetX = X + 2; PetY = Y; PetAlvo = null; Diz("invoquei a súcubo"); }
            else if (q == "armadura") { if (armaduraAte - t > 120) Conte("Armadura renovada com tempo sobrando"); armaduraAte = t + 1800; }
            else if (q == "conversao") { if (Vida < 0.16) { Erro("Vida insuficiente."); return; } Vida -= 0.14; Mana = Math.Min(1, Mana + 0.12); }
            else if (q == "uivo") { uivoAte = t + 40; int n = 0; foreach (var m in Mobs) if (m.Vivo && AMim(m) <= 10) { n++; m.MedoAte = t + Sorteio(6, 12); m.MedoDir = Sorteio(0, 6.28); if (m.Vitima == 0) Briga(m, 1); } Conte("uivo em " + n + " mob(s)"); Diz("Uivo pegou " + n); }
            else if (q == "medo") { if (Alvo != null && Alvo.Vivo) { Alvo.MedoAte = t + Sorteio(6, 12); Alvo.MedoDir = Sorteio(0, 6.28); Seguro(Alvo); } }
        }
        public void Botao(uint f)
        {
            if (f != 4 && f != 16) return;   // só ao soltar
            if (Fora != Onde.Mundo) { if (f == 4) CliqueFora(); else Conte("!! botão direito na tela " + Fora); return; }
            if (Menu) { Conte("clique com o menu aberto"); return; }
            bool dir = f == 16; Mob achei = null; double melhor = 1e9;
            foreach (var m in Mobs)
            {
                if (!m.Vivo) continue; int px, py; if (!NaTela(m, out px, out py)) continue;
                if (Math.Abs(MouseX - px) <= 68 && Math.Abs(MouseY - py) <= 11) { double d = AMim(m); if (d < melhor) { melhor = d; achei = m; } }
            }
            if (dir && Cen.SemClique && achei == null)   // botão direito no corpo
                foreach (var m in Mobs) { int px, py; if (m.Vivo || AMim(m) > 5.5 || !NaTela(m, out px, out py)) continue; if (Math.Abs(MouseX - px) <= 60 && MouseY - py > 25 && MouseY - py < 120) { Conte("clique no corpo"); PegaLoot(m); return; } }
            Conte(achei != null ? "clique num mob" : "clique no chão");
            if (achei != null) { if (sorte.NextDouble() < 0.02) { Conte("clique perdido"); return; } Seleciona(achei); }
            else if (!dir) { Alvo = null; varinha = false; }
        }

        // ---------- câmera: 25 m atrás do personagem, olhando 30° para baixo ----------
        const double Cam = 25, Foco = 1250; static readonly double CosC = Math.Cos(Math.PI / 6), SinC = 0.5;
        public bool NaTela(Mob m, out int sx, out int sy)
        {
            double dx = m.X - X, dy = m.Y - Y, fx = -Math.Sin(Dir), fy = -Math.Cos(Dir), f = dx * fx + dy * fy, r = dx * -fy + dy * fx;   // f = para a frente, r = para a direita
            double z = Cam + f * CosC; sx = sy = 0; if (z < 4 || AMim(m) > 41) return false;
            sx = (int)(960 + Foco * r / z); sy = (int)(560 - Foco * (f * SinC + 2.3 * CosC) / z);
            return sx > -70 && sx < W + 70 && sy > 10 && sy < H - 10;
        }

        public sealed class PlacaCerta { public int X, Y; public double Vida; public bool Alvo, Livre; }
        public sealed class Certo { public bool Conjura, ConjuraNoFim, Aviso; public readonly List<PlacaCerta> Placas = new List<PlacaCerta>(); }
        public Certo Verdade()   // o que está desenhado na tela agora (para conferir as leituras)
        {
            var q = new Certo { Conjura = conj != null || canal != null, Aviso = t < erroAte && erro.Length > 0 };
            double fr = conj != null ? (t - conjIni) / Math.Max(0.1, conjFim - conjIni) : canal != null ? (canalFim - t) / Math.Max(0.1, canalFim - canalIni) : 1; q.ConjuraNoFim = fr < 0.04;
            foreach (var m in Mobs) { int sx, sy; if (m.Vivo && NaTela(m, out sx, out sy)) q.Placas.Add(new PlacaCerta { X = sx, Y = sy, Vida = m.Vida, Alvo = m == Alvo }); }
            foreach (var a in q.Placas)   // inteira na tela, longe da interface, do chat, dos avisos e das outras barras
                a.Livre = a.X > 285 && a.X < 1560 && a.Y > 190 && a.Y < 640 && !(t < tontoAte && Math.Abs(a.X - 960) < 220 && a.Y > 410 && a.Y < 520) && !(t < expFlutEm + 1.7 && Math.Abs(a.X - 960) < 240 && a.Y > 330 && a.Y < 560)
                    && !q.Placas.Any(b => b != a && Math.Abs(b.X - a.X) < 170 && Math.Abs(b.Y - a.Y) < 40) && !Pincel.UI.Any(u => a.X + 95 > u[0] && a.X - 70 < u[0] + u[2] && a.Y + 12 > u[1] && a.Y - 24 < u[1] + u[3]);
            return q;
        }

        // ---------- a tela ----------
        public Frame Pinta()
        {
            if (Fora != Onde.Mundo) return new Frame(W, H, telas[Fora].Px, 0, 0);
            var px = new int[W * H]; pin.Px = px;
            pin.Areia(Girei * 21.8, Andei * 18);
            var vis = new List<Tuple<double, Mob, int, int>>(); foreach (var m in Mobs) { int sx, sy; if (m.Vivo && NaTela(m, out sx, out sy)) vis.Add(Tuple.Create(AMim(m), m, sx, sy)); }
            foreach (var v in vis.OrderBy(v => v.Item2 == Alvo).ThenByDescending(v => v.Item1)) pin.Placa(v.Item3, v.Item4, v.Item2.Vida, v.Item2 == Alvo);   // a barra do alvo fica por cima das outras
            if (t >= expFlutEm && t < expFlutEm + 1.6) pin.ExpFlutuante(expFlut, (t - expFlutEm) / 1.6);
            pin.Fixos(EmBriga, !Pet, t > armaduraAte);
            pin.Barra(718, 872, 873, 886, Vida, 0, Vida < 0.995 && t % 7 < 6); pin.Barra(718, 872, 891, 902, Mana, 1, true);
            if (Pet) pin.Barra(1086, 1153, 915, 924, PetVida, 0, true);
            pin.ExpBarra(Exp);
            bool foraAlc = Alvo != null && Alvo.Vivo && AMim(Alvo) > 30;
            pin.Botoes(t < gcdAte ? (gcdAte - t) / gcdTot : 0, foraAlc, !varinha ? 0 : (t % 0.8) < 0.4 ? 1.3 : 1.16, Pedra, t < pedraAte);
            if (Alvo != null) { pin.QuadroAlvo(Alvo.Nome, Alvo.Vida, !Alvo.Vivo, Alvo.VidaTotal); if (Alvo.Vivo) pin.Debuffs(Icones()); }
            if (conj != null) pin.Conjura((t - conjIni) / Math.Max(0.1, conjFim - conjIni), false); else if (canal != null) pin.Conjura((canalFim - t) / Math.Max(0.1, canalFim - canalIni), true);
            if (t < erroAte && erro.Length > 0) pin.Aviso(erro);
            if (t < tontoAte) pin.Perda(tontoTexto, tontoAte - t);
            pin.Conversa(Chat, t);
            if (Menu) pin.MenuJogo();
            if (Cen.SemFarol) pin.Coordenadas(X / PorX, Y / PorY); else pin.Farol(X / PorX, Y / PorY, Dir, Almas, Cen.BolsaCheia && t > 240 ? 0 : 40);
            return new Frame(W, H, px, 0, 0);
        }
    }

    // desenha a tela com pedaços dos quadros reais dele
    sealed class Pincel
    {
        public int[] Px; const int W = 1920, H = 1080; readonly Frame b, d; readonly int[] areia; const int Aw = 1240, Ah = 1160; readonly int al = Aw + W;
        readonly Dictionary<string, int[]> icone = new Dictionary<string, int[]>(); readonly int[] pedra0, pedra1; readonly Dictionary<string, Tuple<int, int, byte[]>> textos = new Dictionary<string, Tuple<int, int, byte[]>>();
        readonly double[] ang = new double[38 * 38]; int ox, oy;
        static Frame Abre(string p) { using (var x = new Bitmap(p)) return Frame.FromBitmap(x, 0, 0); }
        // outros chãos: a mesma areia pintada do escuro ao claro de cada lugar. "noite", "grama" e "hibernia" (a neve roxa) foram medidos nas fotos e nos prints dele; os
        // outros são cores prováveis das regiões do 51 ao 60, só para achar leitura que dependa da cor do chão
        public static readonly Dictionary<string, int[]> Chaos = new Dictionary<string, int[]>
        {
            { "noite", new[] { 50, 62, 78, 80, 130, 199 } }, { "grama", new[] { 24, 50, 20, 70, 100, 40 } }, { "vermelho", new[] { 95, 40, 25, 168, 82, 50 } }, { "neve", new[] { 165, 180, 200, 242, 247, 253 } },
            { "marrom", new[] { 58, 36, 25, 118, 82, 52 } }, { "laranja", new[] { 118, 68, 25, 205, 138, 60 } }, { "cinza", new[] { 36, 31, 31, 98, 88, 82 } }, { "roxo", new[] { 48, 32, 62, 120, 88, 140 } },
            { "hibernia", new[] { 58, 43, 66, 206, 174, 218 } }
        };
        public Pincel(string q, string chao = "")
        {
            b = Abre(Path.Combine(q, "areia_sem_alvo.png")); d = Abre(Path.Combine(q, "debuffs_areia.png"));
            // chão: um pedaço limpo de areia (0..620, 110..690), espelhado para emendar
            areia = new int[al * Ah];
            for (int y = 0; y < Ah; y++) for (int x = 0; x < al; x++) { int u = x % Aw, v = y; if (u >= Aw / 2) u = Aw - 1 - u; if (v >= Ah / 2) v = Ah - 1 - v; areia[y * al + x] = b.Px[(110 + v) * W + u]; }
            if (chao.Length > 0)
            {
                int[] t; if (!Chaos.TryGetValue(chao, out t)) throw new Exception("não conheço o chão " + chao);
                var luz = new List<int>(); for (int i = 0; i < areia.Length; i += 97) luz.Add(Frame.R(areia[i]) + Frame.G(areia[i]) + Frame.B(areia[i])); luz.Sort(); double lo = luz[luz.Count / 50], hi = luz[luz.Count - 1 - luz.Count / 50];
                for (int i = 0; i < areia.Length; i++)
                {
                    double u = Math.Max(0, Math.Min(1, (Frame.R(areia[i]) + Frame.G(areia[i]) + Frame.B(areia[i]) - lo) / (hi - lo))); if (chao == "noite") u = u * u * u;   // de noite quase tudo é escuro, com riscos claros
                    areia[i] = Rgb(t[0] + (t[3] - t[0]) * u, t[1] + (t[4] - t[1]) * u, t[2] + (t[5] - t[2]) * u);
                }
            }
            for (int i = 0; i < 3; i++) icone[new[] { "4", "3", "2" }[i]] = Corta(d, 1185 + 24 * i, 724, 24, 26);
            icone["dreno"] = Corta(Abre(Path.Combine(q, "pet_nivel50.png")), 1257, 724, 24, 26);
            var p1 = Abre(Path.Combine(q, "pedra_um.png")); var p0 = Abre(Path.Combine(q, "pedra_zero.png")); pedra1 = Corta(p1, 1084, 734, 42, 40); pedra0 = Corta(p0, 1084, 734, 42, 40);
            for (int y = 0; y < 38; y++) for (int x = 0; x < 38; x++) { double a = Math.Atan2(x - 18.5, 18.5 - y) / (2 * Math.PI); ang[y * 38 + x] = a < 0 ? a + 1 : a; }
        }
        static int[] Corta(Frame f, int x, int y, int w, int h) { var r = new int[w * h]; for (int i = 0; i < h; i++) Buffer.BlockCopy(f.Px, ((y + i) * W + x) * 4, r, i * w * 4, w * 4); return r; }
        void Cola(int[] p, int w, int h, int x, int y) { for (int i = 0; i < h; i++) { int yy = y + i; if (yy < 0 || yy >= H) continue; int a = Math.Max(0, -x), z = Math.Min(w, W - x); if (z > a) Buffer.BlockCopy(p, (i * w + a) * 4, Px, (yy * W + x + a) * 4, (z - a) * 4); } }
        void Copia(Frame f, int x, int y, int w, int h) { for (int i = 0; i < h; i++) Buffer.BlockCopy(f.Px, ((y + i) * W + x) * 4, Px, ((y + i) * W + x) * 4, w * 4); }
        void Ret(int x, int y, int w, int h, int c) { c |= unchecked((int)0xFF000000); for (int yy = Math.Max(0, y); yy < Math.Min(H, y + h); yy++) for (int xx = Math.Max(0, x); xx < Math.Min(W, x + w); xx++) Px[yy * W + xx] = c; }
        public void Areia(double gira, double anda)
        {
            ox = (int)(-gira % Aw); if (ox < 0) ox += Aw; oy = (int)(-anda % Ah); if (oy < 0) oy += Ah;
            for (int y = 0; y < H; y++) Buffer.BlockCopy(areia, (((y + oy) % Ah) * al + ox) * 4, Px, y * W * 4, W * 4);
        }
        Tuple<int, int, byte[]> Tinta(string s, string fonte, float tam, FontStyle st)
        {
            string k = fonte + tam + st + s; Tuple<int, int, byte[]> r; if (textos.TryGetValue(k, out r)) return r;
            if (textos.Count > 4000) textos.Clear();
            using (var fo = new Font(fonte, tam, st, GraphicsUnit.Pixel)) using (var mede = new Bitmap(1, 1)) using (var gm = Graphics.FromImage(mede))
            {
                var z = gm.MeasureString(s, fo, 4000, StringFormat.GenericTypographic); int w = (int)z.Width + 6, h = (int)z.Height + 2;
                using (var bm = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb)) using (var g = Graphics.FromImage(bm))
                {
                    g.Clear(Color.Black); g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit; g.DrawString(s, fo, Brushes.White, 1, 0, StringFormat.GenericTypographic);
                    var f = Frame.FromBitmap(bm, 0, 0); var a = new byte[w * h]; for (int i = 0; i < a.Length; i++) a[i] = (byte)Frame.R(f.Px[i]); r = Tuple.Create(w, h, a);
                }
            }
            textos[k] = r; return r;
        }
        void Texto(Tuple<int, int, byte[]> m, int x, int y, int cor, bool sombra, double op = 1)
        {
            for (int passo = sombra ? 0 : 1; passo < 2; passo++)
                for (int j = 0; j < m.Item2; j++)
                    for (int i = 0; i < m.Item1; i++)
                    {
                        int a = (int)(m.Item3[j * m.Item1 + i] * op); if (a == 0) continue; int xx = x + i + (passo == 0 ? 1 : 0), yy = y + j + (passo == 0 ? 1 : 0); if (xx < 0 || yy < 0 || xx >= W || yy >= H) continue;
                        int o = Px[yy * W + xx], c = passo == 0 ? 0 : cor, na = 255 - a;
                        Px[yy * W + xx] = unchecked((int)0xFF000000) | ((((o >> 16) & 255) * na + ((c >> 16) & 255) * a) / 255 << 16) | ((((o >> 8) & 255) * na + ((c >> 8) & 255) * a) / 255 << 8) | (((o & 255) * na + (c & 255) * a) / 255);
                    }
        }
        // a barra de mob do quadro real: miolo x 1204..1329, y 634..643; caixinha do nível à direita; nome em cima
        public void Placa(int cx, int cy, double vida, bool alvo)
        {
            int x = cx - 62 - 4, y = cy - 22;   // canto do recorte: a barra começa em x+4
            for (int j = 0; j < 31; j++)
            {
                int yy = y + j; if (yy < 0 || yy >= H) continue;
                for (int i = 0; i < 158; i++)
                {
                    int xx = x + i; if (xx < 0 || xx >= W) continue; int c = b.Px[(616 + j) * W + 1200 + i];
                    if (j >= 18 && j < 28 && i >= 4 + (int)(126 * vida) && i < 130) c = unchecked((int)0xFF1C1210);
                    Px[yy * W + xx] = c;
                }
            }
            if (!alvo) return;
            Ret(x + 2, y + 14, 131, 2, 0xFFE93C); Ret(x + 2, y + 30, 131, 2, 0xFFE93C); Ret(x + 1, y + 14, 2, 18, 0xFFE93C); Ret(x + 131, y + 14, 2, 18, 0xFFE93C);
        }
        public static readonly int[][] UI = { new[] { 0, 840, 30, 220 }, new[] { 30, 900, 342, 155 }, new[] { 380, 928, 602, 20 }, new[] { 494, 0, 950, 84 }, new[] { 640, 730, 530, 92 }, new[] { 620, 828, 262, 104 }, new[] { 1595, 0, 90, 46 }, new[] { 1695, 14, 215, 242 }, new[] { 795, 984, 325, 96 }, new[] { 1236, 1048, 300, 32 }, new[] { 1445, 818, 475, 234 } };
        public void Fixos(bool briga, bool semPet, bool semArmadura)
        {
            foreach (var r in UI)
            {
                if (r[0] == 1595 && semArmadura) { Copia(b, 1637, 0, 48, 46); continue; }
                Copia(briga && r[0] == 620 ? d : b, r[0], r[1], r[2], r[3]);
            }
            if (!semPet) Copia(b, 1040, 896, 120, 46);
        }
        // tipo 0 = verde (vida), 1 = azul (mana); a cor cheia e a vazia vêm do próprio quadro
        public void Barra(int x0, int x1, int y0, int y1, double v, int tipo, bool x)
        {
            int n = (int)Math.Round((x1 - x0 + 1) * Math.Max(0, Math.Min(1, v)));
            for (int y = y0; y <= y1; y++)
            {
                double k = 0.75 + 0.25 * Math.Sin((y - y0 + 1) * Math.PI / (y1 - y0 + 2));
                int cheio = tipo == 0 ? Rgb(38 * k, 150 * k, 30 * k) : Rgb(28 * k, 60 * k, 185 * k);
                for (int i = x0; i <= x1; i++) Px[y * W + i] = i - x0 < n ? cheio : unchecked((int)0xFF2A1E16);
            }
        }
        static int Rgb(double r, double g, double bb) { return unchecked((int)0xFF000000) | ((int)r << 16) | ((int)g << 8) | (int)bb; }
        int Chao(int x, int y, double k, int r, int g, int bb) { int c = areia[((y + oy) % Ah) * al + ox + x]; return Rgb(Math.Min(255, r + k * Frame.R(c)), Math.Min(255, g + k * Frame.G(c)), Math.Min(255, bb + k * Frame.B(c))); }
        // a parte vazia da barra deixa passar 40% do chão (medido na areia, de noite e na neve)
        public void ExpBarra(double v)
        {
            int n = (int)(592 * v);
            for (int y = 934; y <= 943; y++) for (int i = 0; i < 592; i++) Px[y * W + 384 + i] = i < n ? unchecked((int)0xFF502A70) : Chao(384 + i, y, 0.40, 0, 0, 0);
        }
        // pisca = 0: varinha desligada — o botão dela fica igual o tempo todo, nem a trava das outras magias roda nele (gravado no jogo dele, 22/12)
        public void Botoes(double gcd, bool foraAlc, double pisca, int pedra, bool pedraRecarga)
        {
            Cola(pedra > 0 ? pedra1 : pedra0, 42, 40, 1084, 734);
            for (int linha = 0; linha < 2; linha++)
                for (int k = 0; k < 12; k++)
                {
                    int cx = 684 + 42 * k + (k > 5 ? 1 : 0), cy = linha == 0 ? 754 : 798; double g = gcd;
                    if (linha == 0 && k == 10) { if (pedraRecarga) g = 1; }
                    bool um = linha == 1 && k == 0; if (um && pisca <= 0) g = 0;
                    if (g > 0 || um && pisca > 0)
                        for (int y = 0; y < 38; y++) for (int x = 0; x < 38; x++)
                            {
                                double e = (um ? pisca : 1) * (g > 0 && ang[y * 38 + x] >= 1 - g ? 0.35 : 1); if (e == 1) continue; int p = (cy - 19 + y) * W + cx - 19 + x, c = Px[p]; if (y > 22 && x > 18 && linha == 0) continue;
                                Px[p] = Rgb(Math.Min(255, ((c >> 16) & 255) * e), Math.Min(255, ((c >> 8) & 255) * e), Math.Min(255, (c & 255) * e));
                            }
                    if (foraAlc && ((linha == 1 && k <= 3) || (linha == 0 && k == 5)))   // o número da tecla fica vermelho
                        for (int y = cy - 15; y < cy - 4; y++) for (int x = cx - 3; x < cx + 18; x++) { int c = Px[y * W + x]; int mn = Math.Min((c >> 16) & 255, Math.Min((c >> 8) & 255, c & 255)); if (mn > 110) Px[y * W + x] = unchecked((int)0xFFCC1A1A); }
                }
        }
        // o começo da barra fica debaixo da moldura (com menos de ~3% de vida não sobra verde) e o WoW escreve a vida em cima: "66 / 4.364"
        public void QuadroAlvo(string nome, double vida, bool morto, int total)
        {
            Copia(d, 1180, 664, 200, 60);
            for (int y = 680; y <= 694; y++) for (int x = 1186; x < 1306; x++) Px[y * W + x] = Chao(x, y, 0.28, 80, 12, 9);   // a faixa do nome também é meio transparente: na neve clara sai (137,60,70)
            string n = nome.Length > 20 ? nome.Substring(0, 19) + "..." : nome; Texto(Tinta(n, "Arial", 11, FontStyle.Regular), 1188, 680, 0xFFD200, true);
            Barra(1187, 1304, 697, 709, morto ? 0 : (121 * vida - 3) / 118, 0, true); var pt = new CultureInfo("pt-BR");
            if (morto) Texto(Tinta("Morto", "Arial", 12, FontStyle.Bold), 1228, 696, 0xFFD200, false);
            else { var m = Tinta(Math.Max(1, (int)Math.Round(vida * total)).ToString("#,0", pt) + " / " + total.ToString("#,0", pt), "Arial", 11, FontStyle.Bold); Texto(m, 1246 - m.Item1 / 2, 697, 0xFFFFFF, true); }
        }
        public void Debuffs(List<KeyValuePair<string, double>> l) { for (int i = 0; i < l.Count && i < 6; i++) { Cola(icone[l[i].Key], 24, 26, 1185 + 24 * i, 724); Ponteiro(1186 + 24 * i, 725, l[i].Value); } }
        // o relógio que o WoW desenha em cima do ícone: o tempo que já passou fica escuro e um ponteiro claro gira a partir do alto
        void Ponteiro(int x, int y, double v)
        {
            v = Math.Max(0, Math.Min(1, v)); double sx = Math.Sin(v * 2 * Math.PI), sy = -Math.Cos(v * 2 * Math.PI);
            for (int j = 2; j < 20; j++) for (int i = 2; i < 20; i++)
            {
                double dx = i - 10.5, dy = j - 10.5, a = Math.Atan2(dx, -dy) / (2 * Math.PI); if (a < 0) a += 1; int p = (y + j) * W + x + i, c = Px[p];
                if (dx * sx + dy * sy > 0 && Math.Abs(dx * sy - dy * sx) < 1) Px[p] = Rgb(252, 222, 112); else if (a < v) Px[p] = Rgb(Frame.R(c) * 0.5, Frame.G(c) * 0.5, Frame.B(c) * 0.5);
            }
        }
        public void Conjura(double v, bool canal)
        {
            Ret(852, 838, 220, 23, 0x1A1410); int n = (int)(208 * Math.Max(0, Math.Min(1, v)));
            for (int y = 842; y <= 856; y++) for (int i = 0; i < n; i++) Px[y * W + 858 + i] = canal ? unchecked((int)0xFF1E9A28) : unchecked((int)0xFFD8A020);
        }
        public void Aviso(string s) { var m = Tinta(s, "Arial", 19, FontStyle.Bold); Texto(m, 960 - m.Item1 / 2, 121, 0xFF2020, true); }
        public void Perda(string s, double seg)
        {
            for (int y = 433; y < 492; y++) for (int x = 830; x < 1090; x++) { int c = Px[y * W + x]; Px[y * W + x] = unchecked((int)0xFF000000) | ((c >> 16) & 255) * 45 / 100 << 16 | ((c >> 8) & 255) * 45 / 100 << 8 | (c & 255) * 45 / 100; }   // a faixa escura atrás do texto
            Ret(865, 430, 190, 3, 0xD01010); Ret(865, 492, 190, 3, 0xD01010);
            var m = Tinta(s, "Arial", 20, FontStyle.Bold); Texto(m, 960 - m.Item1 / 2, 440, 0xFFD200, true); m = Tinta(seg.ToString("0.0", new CultureInfo("pt-BR")) + " segundos", "Arial", 16, FontStyle.Bold); Texto(m, 960 - m.Item1 / 2, 466, 0xFFFFFF, true);
        }
        public void ExpFlutuante(int n, double p) { var m = Tinta("EXP: " + n, "Times New Roman", 44, FontStyle.Bold); Texto(m, 960 - m.Item1 / 2, (int)(480 - 130 * p), 0x96007E, false); }
        // o chat é transparente: as letras ficam em cima do chão, que anda com a câmera, e cada linha some uns 2 min depois de entrar
        public void Conversa(List<Fala> l, double t)
        {
            for (int y = 842; y < 1053; y++) for (int x = 1447; x < W; x++) { int c = areia[((y + oy) % Ah) * al + ox + x]; Px[y * W + x] = unchecked((int)0xFF000000) | ((c >> 16) & 255) * 71 / 100 << 16 | ((c >> 8) & 255) * 71 / 100 << 8 | (c & 255) * 71 / 100; }   // o painel escurece o chão em ~30%
            int yy = 1032;   // a linha de baixo do jogo ocupa y 1037..1048, com o pé das letras em 1045
            for (int i = l.Count - 1; i >= 0 && yy > 846; i--, yy -= 12)
            {
                double op = Math.Min(1, (123 - (t - l[i].T)) / 3); if (op <= 0) continue;
                if (l[i].Cor == 1)
                {
                    int p = l[i].S.IndexOf('['); var a = Tinta(l[i].S.Substring(0, p), "Arial Narrow", 13, FontStyle.Regular); Texto(a, 1448, yy, 0x00A000, true, op);
                    Texto(Tinta(l[i].S.Substring(p), "Arial Narrow", 13, FontStyle.Regular), 1448 + a.Item1 - 1, yy, l[i].S.Contains("Seca") || l[i].S.Contains("Vazia") ? 0x9D9D9D : 0xE6E6E6, true, op);
                }
                else Texto(Tinta(l[i].S, "Arial Narrow", 13, FontStyle.Regular), 1448, yy, l[i].Cor == 0 ? 0x6F6FFF : 0xD8D800, true, op);   // mesma largura da letra do jogo ("Você recebe o saque:" = 104 px)
            }
        }
        public void MenuJogo() { Ret(850, 340, 220, 420, 0x15100C); for (int i = 0; i < 12; i++) Ret(866, 360 + 32 * i, 188, 22, 0x7A1210); }
        // o texto embaixo do minimapa ("48.6, 51.0"), com as letras que o bot tem guardadas do jogo dele
        static List<KeyValuePair<char, double[]>> letras;
        public void Coordenadas(double mx, double my)
        {
            if (letras == null) letras = (List<KeyValuePair<char, double[]>>)typeof(CoordReader).GetProperty("Samples", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null, null);
            string s = mx.ToString("0.0", CultureInfo.InvariantCulture) + ", " + my.ToString("0.0", CultureInfo.InvariantCulture); int x = 1774, pe = 225; Ret(1762, 213, 96, 18, 0x101010);
            foreach (char ch in s)
            {
                if (ch == ' ') { x += 4; continue; }
                if (ch == '.' || ch == ',') { Ret(x + 1, pe - 1, 2, 2, 0xE8E8E8); x += 4; continue; }
                var g = letras.First(l => l.Key == ch).Value;
                for (int i = 0; i < 60; i++) { int v = 16 + (int)(g[i] * 220); Px[(pe - 7 + i / 6) * W + x + i % 6] = v << 16 | v << 8 | v; }
                x += 7;
            }
        }
        public void Farol(double mx, double my, double dir, int almas, int livres)
        {
            Func<int, int, int> cor = (hi, lo) => hi << 16 | lo << 8 | (hi * 7 + lo * 13 + 101) % 256;
            Func<double, int> n16 = v => { int n = Math.Max(0, Math.Min(65535, (int)Math.Floor(v * 65535 + 0.5))); return cor(n / 256, n % 256); };
            int[] c = { 0xFF00FF, n16(mx / 100), n16(my / 100), n16(dir / (2 * Math.PI)), cor(0, 0), 0x00FFFF, cor(0, 23), cor(200, 10), cor(0, 0), cor(20, 30), cor(0, 0), cor(2, 9), cor(96, livres), cor(165, almas), cor(90, 255 - almas) };
            for (int i = 0; i < 15; i++) Ret(i * 6, 0, 6, 6, c[i]);
        }
    }

    // ---------- a caçada ----------
    static class Simulador
    {
        const BindingFlags BF = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static StreamWriter saida; static readonly object g = new object();
        static readonly List<string> estranho = new List<string>();
        public static void Quebrou(string s) { Escreve("QUEBROU: " + s); lock (estranho) estranho.Add("exceção: " + s.Split('\n')[0]); }
        static void Escreve(string s) { lock (g) { saida.WriteLine(Relogio.Agora.ToString("HH:mm:ss.f") + "  " + s); } }
        static object Campo(object o, string n) { var f = o.GetType().GetField(n, BF); if (f == null) throw new Exception("campo " + n + " não existe mais"); return f.GetValue(o); }

        // o desenho da Ruína da Agonia que ficou guardado no PC dele em 22/12 04:08 (cor de cada pedaço do ícone)
        const string RuinaTorta = "0.528;0.1906;0.2811;0.6635;0.2362;0.1;0.4375;0.3517;0.2107;0.5074;0.3052;0.1872;0.5013;0.1877;0.3108;0.3564;0.3389;0.3046;0.3683;0.3519;0.2796;0.3759;0.334;0.2898;" +
            "0.5878;0.1209;0.291;0.3586;0.3408;0.3004;0.3539;0.3432;0.3026;0.3385;0.3326;0.3287;0.5345;0.1819;0.2833;0.4326;0.3234;0.2437;0.3387;0.3314;0.3297;0.403;0.3232;0.2736";
        // Mundo.exe <segundos> <semente> <cenário> <pasta dos quadros> <arquivo de saída> [foto]
        [STAThread]
        static int Main(string[] a)
        {
            int seg = int.Parse(a[0]), semente = int.Parse(a[1]); Palco.Guarda = Environment.GetEnvironmentVariable("NVS_MUNDO_GUARDA") == "1"; saida = new StreamWriter(a[4], false, new UTF8Encoding(false)) { AutoFlush = true };
            Relogio.Principal(); long ultimo = -1; int parado = 0;
            var cao = new System.Threading.Timer(_ => { long n = Relogio.Ticks; if (n == ultimo) { if (++parado >= 8) { Console.WriteLine("TRAVOU em " + Relogio.Agora.ToString("HH:mm:ss.f")); Environment.Exit(3); } } else { parado = 0; ultimo = n; } }, null, 5000, 5000);
            var c = Config.Load(); c.GetType().GetField("noSave", BF).SetValue(c, true);
            c.ObsPrints = false; c.DeathCam = false; c.OpenBag = false; c.TurnCalibrated = Relogio.Agora.ToString("yyyy-MM-dd");
            if (((List<MapPos>)typeof(Bot).GetMethod("ParseRoute", BF).Invoke(null, new object[] { c.Route })).Count < 3)   // ele está sem rota marcada: uma volta de 16 pontos
                c.Route = string.Join(";", Enumerable.Range(0, 16).Select(i => string.Format(CultureInfo.InvariantCulture, "{0:0.00},{1:0.00}", 50 + 2.0 * Math.Cos(i * Math.PI / 8), 48 + 2.8 * Math.Sin(i * Math.PI / 8))).ToArray());
            var rota = (List<MapPos>)typeof(Bot).GetMethod("ParseRoute", BF).Invoke(null, new object[] { c.Route });
            var m = new Mundo(c, Cenario.De(a[2]), semente, rota, a[3]); Palco.M = m; Relogio.Passo = m.Avanca; m.Diz = s => Escreve("            ~ " + s);
            if (m.Cen.SemRota) c.RouteOn = false; if (m.Cen.SemClique) c.ClickMoveLoot = false;
            if (m.Cen.Torto) { string ap = Path.Combine(Environment.GetEnvironmentVariable("NVS_TESTE_DADOS"), "aprendizado.ini"); File.WriteAllLines(ap, File.ReadAllLines(ap).Where(l => !l.StartsWith("Debuff_3=")).Concat(new[] { "Debuff_3=" + RuinaTorta }).ToArray()); }
            var b = new Bot(c); b.Avoid = new Rectangle(471, 6, 979, 74); int pct = 0;
            b.OnLog += (msg, k) => { var s = b.Snap; Escreve(string.Format("[{0}]  v{1:0} m{2:0} p{3:0} a{4:0} | v{5:0} m{6:0} {7}{8}{9}  {10}", b.Step, s.Hp * 100, s.Mana * 100, s.PetHp * 100, s.TargetHp * 100, m.Vida * 100, m.Mana * 100, m.Sentado ? "s" : "", m.EmMim > 0 ? "e" + m.EmMim : "", m.Varinha ? "w" : m.Canalizando ? "c" : "", msg)); };
            if (a.Length > 5) { Relogio.Dorme(500); for (int i = 0; i < 2; i++) { var f = m.Pinta(); using (var bm = f.Crop(0, 0, f.W, f.H)) bm.Save(a[5] + i + ".png"); m.Alvo = m.Mobs.OrderBy(z => Math.Abs(z.X - m.X) + Math.Abs(z.Y - m.Y)).First(); m.Alvo.X = m.X - 12 * Math.Sin(m.Dir); m.Alvo.Y = m.Y - 12 * Math.Cos(m.Dir); foreach (var k in new[] { "4", "3", "2" }) m.Alvo.Efeitos.Add(new Efeito { Tecla = k, Ate = 99 }); } return 0; }
            int pegos = 0, saques = 0; b.OnLog += (msg, k) =>   // o que ele diz do loot x o que aconteceu
            {
                if (Palco.Guarda && msg.StartsWith("Saque: ")) Palco.Salva(a[4].Replace(".txt", "-saque" + ++saques), 1);
                if (msg.StartsWith("Não li a mensagem de EXP")) { m.Conte("!! não leu o EXP"); if (Palco.Guarda) Palco.Salva(a[4].Replace(".txt", "-semexp" + m.Conta["!! não leu o EXP"]), 99, new Rectangle(0, 0, 1920, 1080)); }
                var ex = System.Text.RegularExpressions.Regex.Match(msg, @"(?:^|\()\+(\d+) EXP(?:$|\))");
                if (ex.Success) lock (m.UltimosExp)
                {
                    int v = int.Parse(ex.Groups[1].Value), nn = m.UltimosExp.Count;
                    var novos = m.UltimosExp.Where((z, i) => i == nn - 1 || m.T - m.UltimosExpEm[i] < 8).ToList();   // o que os mobs que morreram agora há pouco deram (a soma vale)
                    if (nn > 0 && !novos.Contains(v) && novos.Sum() != v) { Escreve("            !! leu +" + v + " EXP e era " + m.UltimosExp[nn - 1]); m.Conte("!! leu o EXP errado"); if (Palco.Guarda) Palco.Salva(a[4].Replace(".txt", "-exp" + m.Conta["!! leu o EXP errado"]), 99, new Rectangle(700, 280, 520, 320)); }
                }
                if (msg.StartsWith("Mob morto!")) pegos = m.LootPego;
                else if (msg.StartsWith("Loot pego") || msg.StartsWith("Loot: ")) { if (m.LootPego == pegos) { Escreve("            !! disse que pegou o loot e não pegou; no chat (idade em s): " + string.Join(" | ", m.Chat.Select(z => (m.T - z.T).ToString("0.0") + " " + z.S).ToArray())); m.Conte("!! disse que pegou o loot e não pegou"); if (Palco.Guarda) Palco.Salva(a[4].Replace(".txt", "-falso" + m.Conta["!! disse que pegou o loot e não pegou"])); } pegos = m.LootPego; }
                else if (msg.Contains("ficou sem loot") && m.LootPego > pegos) { Escreve("            !! pegou o loot e não viu"); m.Conte("!! pegou o loot e não viu"); if (Palco.Guarda) Palco.Salva(a[4].Replace(".txt", "-perdido" + m.Conta["!! pegou o loot e não viu"])); pegos = m.LootPego; }
            };
            b.Start();
            var vig = new Vigia(b, m); double prox = m.Cen.PausaCada; var olho = new Leitor(m, a[4].Replace(".txt", ""));
            while (Relogio.Seg < seg && !m.Morto && b.IsRunning()) { Relogio.Dorme(250); vig.Olha(Escreve); if (pct % 4 == 0) olho.Confere(Escreve); if (prox > 0 && Relogio.Seg > prox) { prox += m.Cen.PausaCada; b.Pause(); Relogio.Dorme(9000); b.Resume(); } pct++; }
            double fim = Relogio.Seg; if (m.Morto) Relogio.Dorme(8000);
            b.Stop(); b.WaitEnd(5000);
            var r = new StringBuilder();
            r.AppendFormat("{0} semente {1}: {2:0} min, matou {3} (bot contou {4}), {5:0}/h, EXP {6} (bot {7}), loot {8} de {9}, {10}", a[2], semente, fim / 60, m.MortosPorMim, b.Kills, m.MortosPorMim / fim * 3600, (int)m.ExpGanho, b.Xp, m.LootPego, m.LootHavia, m.Morto ? "MORREU" : "vivo").AppendLine();
            if (!m.Morto && fim < seg - 1) r.AppendFormat("   !! o bot parou sozinho aos {0:0} s, na tela {1}", fim, m.Fora).AppendLine();
            if (m.Cen.Queda) r.AppendFormat("   caiu {0}×, voltou {1}× (o bot contou {2}), {3:0} s fora em média; a tela sumiu sozinha {4}×", m.Quedas, m.Voltas, Campo(b, "Drops"), m.TempoFora / Math.Max(1, m.Voltas), m.Sumicos).AppendLine();
            foreach (var kv in vig.Passos.OrderByDescending(z => z.Value).Take(14)) r.AppendFormat("   {0,5:0.0}%  {1}", kv.Value * 25 / fim, kv.Key).AppendLine();
            foreach (var kv in m.Conta.OrderByDescending(z => z.Value)) r.AppendFormat("   {0,5}  {1}", kv.Value, kv.Key).AppendLine();
            lock (estranho) foreach (var x in estranho.Concat(vig.Achados.Select(z => z.Value + "× " + z.Key))) r.AppendLine("   !! " + x);
            foreach (var x in olho.Erros.OrderByDescending(z => z.Value)) r.AppendFormat("   !! leitura: {0} de {1} telas: {2}", x.Value, olho.Telas, x.Key).AppendLine();
            Escreve("RESUMO\n" + r); Console.Write(r); saida.Flush();
            return 0;
        }
        static bool IsRunning(this Bot b) { return b.State != RunState.Stopped; }

        // uma vez por segundo: o que as leituras do bot dizem de uma tela x o que o mundo desenhou nela
        sealed class Leitor
        {
            readonly Mundo m; readonly string nome; public readonly Dictionary<string, int> Erros = new Dictionary<string, int>(); public int Telas;
            public Leitor(Mundo m, string nome) { this.m = m; this.nome = nome; }
            void Se(bool ok, string oque, string detalhe, Frame f, Action<string> diz)
            {
                if (ok) return; int n; Erros.TryGetValue(oque, out n); Erros[oque] = n + 1; if (n >= 3) return;
                diz("            !! leitura: " + oque + " — " + detalhe); if (Palco.Guarda) using (var bm = f.Crop(0, 0, f.W, f.H)) bm.Save(nome + "-leitura-" + Erros.Count + "-" + n + ".png");
            }
            static string P(double v) { return v.ToString("0.00", CultureInfo.InvariantCulture); }
            public void Confere(Action<string> diz)
            {
                if (m.Morto || m.Menu || m.Fora != Mundo.Onde.Mundo) return; Telas++; var f = m.Pinta(); var q = m.Verdade();
                double v = Vision.PlayerHp(f); if (m.Vida > 0.04) Se(Math.Abs(v - m.Vida) <= 0.03, "minha vida", "leu " + P(v) + ", era " + P(m.Vida), f, diz);
                v = Vision.PlayerMana(f); if (m.Mana > 0.04) Se(Math.Abs(v - m.Mana) <= 0.03, "minha mana", "leu " + P(v) + ", era " + P(m.Mana), f, diz);
                v = Vision.PetHp(f); Se(m.Pet ? m.PetVida < 0.06 || Math.Abs(v - m.PetVida) <= 0.05 : v < 0, "vida do pet", "leu " + P(v) + ", era " + (m.Pet ? P(m.PetVida) : "sem pet"), f, diz);
                bool vivo = m.Alvo != null && m.Alvo.Vivo; v = Vision.TargetHp(f); Se(vivo ? v > 0 && Math.Abs(v - m.Alvo.Vida) <= 0.04 : v <= 0, "vida do alvo", "leu " + P(v) + ", era " + (vivo ? P(m.Alvo.Vida) : "sem alvo vivo"), f, diz);
                Se(Vision.TargetFramePresent(f) == (m.Alvo != null), "quadro do alvo", m.Alvo != null ? "tem alvo e não viu" : "viu alvo sem ter", f, diz);
                int db = Vision.TargetDebuffBoxes(f).Count, dv = vivo ? Math.Min(6, m.Icones().Count) : 0; Se(db == dv || dv == 0 && db == 0, "ícones no mob", "leu " + db + ", eram " + dv, f, diz);
                Se(Vision.Casting(f) == q.Conjura || q.ConjuraNoFim, "barra de conjuração", q.Conjura ? "tem e não viu" : "viu sem ter", f, diz);
                Se(Vision.ErrorText(f) == q.Aviso, "aviso vermelho", q.Aviso ? "tem e não viu" : "viu sem ter", f, diz);
                Se(Vision.CombatIcon(f) == m.EmBriga, "em combate", m.EmBriga ? "está e não viu" : "viu sem estar", f, diz);
                v = Vision.XpLevelFill(f); Se(Math.Abs(v - m.Exp) <= 0.01, "barra de EXP", "leu " + P(v) + ", era " + P(m.Exp), f, diz);
                var achou = Vision.FindNameplates(f); foreach (var a in achou) { bool ha = q.Placas.Any(z => Math.Abs(z.X - a.FullCx) <= (z.Livre ? 45 : 130) && Math.Abs(z.Y - (a.Y0 + a.Y1) / 2) <= 16); /* tampada por outra barra ou pela interface: basta um pedaço dela */ Se(ha, "barra de mob que não existe", "em " + a.FullCx + "," + (a.Y0 + a.Y1) / 2, f, diz); }
                foreach (var z in q.Placas.Where(z => z.Livre)) { var a = achou.FirstOrDefault(w => Math.Abs(z.X - w.FullCx) <= 45 && Math.Abs(z.Y - (w.Y0 + w.Y1) / 2) <= 16); Se(a != null || z.Vida < 0.06, "barra de mob que ele não viu", "em " + z.X + "," + z.Y + " vida " + P(z.Vida), f, diz); if (a != null) Se(a.IsTarget == z.Alvo, "qual barra é a do alvo", z.Alvo ? "a do alvo não foi reconhecida" : "uma barra comum passou pela do alvo", f, diz); }
            }
        }

        // olha de fora, 4 vezes por segundo, o que o bot está fazendo de estranho
        sealed class Vigia
        {
            readonly Bot b; readonly Mundo m; public readonly Dictionary<string, double> Passos = new Dictionary<string, double>(); public readonly Dictionary<string, int> Achados = new Dictionary<string, int>();
            readonly Dictionary<string, double> desde = new Dictionary<string, double>(); readonly HashSet<string> dito = new HashSet<string>();
            int faltam;   // mobs que morreram e ele não contou (já ditos)
            public Vigia(Bot b, Mundo m) { this.b = b; this.m = m; }
            void Se(bool v, string oque, double seg, Action<string> diz)
            {
                if (!v) { desde.Remove(oque); dito.Remove(oque); return; }
                double d; if (!desde.TryGetValue(oque, out d)) { desde[oque] = m.T; return; }
                if (m.T - d < seg || !dito.Add(oque)) return;
                int n; Achados.TryGetValue(oque, out n); Achados[oque] = n + 1; diz("            !! " + oque + " há " + seg.ToString("0") + " s");
            }
            public void Olha(Action<string> diz)
            {
                string p = System.Text.RegularExpressions.Regex.Replace(b.Step ?? "", @"[\d,]+", "#"); int i = p.IndexOf(':'); if (i > 0) p = p.Substring(0, i); double n; Passos.TryGetValue(p, out n); Passos[p] = n + 1;
                if (m.Morto || b.State != RunState.Running || m.Fora != Mundo.Onde.Mundo) return;
                bool desc = p.StartsWith("Descansando"), vivo = m.Alvo != null && m.Alvo.Vivo;
                Se(desc && !m.Sentado && !m.EmBriga, "descansando em pé", 6, diz);
                Se(!desc && !m.EmBriga && !m.Andando && !m.Conjurando && m.T - m.ParadoDesde > 12, "parado sem fazer nada (" + p + ")", 8, diz);
                Se(m.EmMim > 0 && !vivo, "apanhando sem alvo", 5, diz);
                Se(m.EmMim > 0 && vivo && m.T - m.UltimoFeito > 6, "apanhando sem causar dano", 3, diz);
                Se(!m.Pet && !m.EmBriga && m.Almas > 0 && m.Mana > 0.3, "sem pet, com alma e mana", 60, diz);
                Se(m.Batendo > 0 && vivo && !m.Varinha && !m.Canalizando && !m.Conjurando && m.T - m.UltimoFeito > 4 && m.Mana < 0.05, "sem mana e sem varinha", 4, diz);
                Se(m.Menu, "Menu do jogo aberto", 3, diz);
                Se(m.Batendo > 0 && m.Sentado, "sentado apanhando", 3, diz);
                Se(m.EmBriga && m.Batendo > 0 && !vivo, "briga sem alvo (pet apanhando ou eu)", 10, diz);
                int falta = m.MortosPorMim - b.Kills; if (falta < faltam) faltam = Math.Max(0, falta);   // às vezes ele conta meio segundo antes de o mob morrer (barra em 0%)
                if (falta > faltam) lock (m.UltimosExp) if (m.T - m.UltimosExpEm[m.UltimosExpEm.Count - 1] > 12)
                { const string nc = "mob que morreu e não foi contado"; int q; Achados.TryGetValue(nc, out q); Achados[nc] = q + 1; faltam = falta; diz("            !! " + nc + " (há " + (m.T - m.UltimosExpEm[m.UltimosExpEm.Count - 1]).ToString("0") + " s, +" + m.UltimosExp[m.UltimosExp.Count - 1] + " EXP)"); }
            }
        }
    }
}
