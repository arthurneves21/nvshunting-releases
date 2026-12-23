using System;
using System.Collections.Generic;
using System.Linq;
using System.Drawing;
using System.Drawing.Imaging;

namespace NvsHunting
{
    public enum Anchor { Left, Center, Right }

    // Pixel snapshot of the WoW client area. Coordinates inside are client pixels.
    public sealed class Frame
    {
        public readonly int W, H;
        public readonly int[] Px;          // 0xAARRGGBB
        public readonly int OX, OY;        // client origin on screen
        public readonly double S;          // UI scale relative to the 1920x1080 reference
        public long At; public int Sent;   // 4.61: quando foi tirada e quantas teclas já tinham saído (Bot.CapNow)
        public double[] Held;              // 4.74 (Regra 102): vida, mana e pet lidos antes de um aviso do WoW parar na frente das barras (Bot.HoldBars)

        public Frame(int w, int h, int[] px, int ox, int oy)
        {
            W = w; H = h; Px = px; OX = ox; OY = oy; S = h / 1080.0;
        }

        public static Frame FromBitmap(Bitmap bmp, int ox, int oy)
        {
            var rect = new Rectangle(0, 0, bmp.Width, bmp.Height);
            var data = bmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            var px = new int[bmp.Width * bmp.Height];
            for (int y = 0; y < bmp.Height; y++)
                System.Runtime.InteropServices.Marshal.Copy(data.Scan0 + y * data.Stride, px, y * bmp.Width, bmp.Width);
            bmp.UnlockBits(data);
            return new Frame(bmp.Width, bmp.Height, px, ox, oy);
        }

        public int X(double refX, Anchor a)
        {
            switch (a)
            {
                case Anchor.Left: return (int)Math.Round(refX * S);
                case Anchor.Right: return (int)Math.Round(W - (1920 - refX) * S);
                default: return (int)Math.Round(W / 2.0 + (refX - 960) * S);
            }
        }
        public int Y(double refY) { return (int)Math.Round(refY * S); }
        public int L(double refLen) { return Math.Max(1, (int)Math.Round(refLen * S)); }

        public double RefX(int x, Anchor a)
        {
            switch (a)
            {
                case Anchor.Left: return x / S;
                case Anchor.Right: return 1920 - (W - x) / S;
                default: return 960 + (x - W / 2.0) / S;
            }
        }
        public double RefY(int y) { return y / S; }

        public bool In(int x, int y) { return x >= 0 && y >= 0 && x < W && y < H; }
        public int Get(int x, int y) { return In(x, y) ? Px[y * W + x] : 0; }
        public static int R(int c) { return (c >> 16) & 255; }
        public static int G(int c) { return (c >> 8) & 255; }
        public static int B(int c) { return c & 255; }

        public Bitmap Crop(int x, int y, int w, int h)
        {
            var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            var row = new int[w];
            for (int j = 0; j < h; j++)
            {
                for (int i = 0; i < w; i++) row[i] = Get(x + i, y + j) | unchecked((int)0xFF000000);
                System.Runtime.InteropServices.Marshal.Copy(row, 0, data.Scan0 + j * data.Stride, w);
            }
            bmp.UnlockBits(data);
            return bmp;
        }
    }

    public sealed class Nameplate
    {
        public int X0, X1, Y0, Y1;     // red-filled part bounds, client px
        public int FullCx;             // centre of the whole bar (filled + empty)
        public int Cy;
        public bool IsTarget;
        public override string ToString() { return string.Format("({0},{1}){2}", FullCx, Cy, IsTarget ? "*" : ""); }
    }

    // Measured on the user's 1920x1080 recording (frames of 2026-11-25_19-10-39.mp4).
    public static class Ref
    {
        // Unit frames (Edit Mode positions from the recording) – centre anchored.
        public const int PlayerBannerX0 = 726, PlayerBannerX1 = 866, PlayerBannerY0 = 853, PlayerBannerY1 = 861;   // 3.96: quadro do jogador maior (print de 15/12 17:11)
        public const int PlayerBarLeft = 718, PlayerBarRight = 872, PlayerBarY = 879;   // 3.96: antes 714–831, y 860
        // 4.65 (Regra 68): espadas cruzadas no canto de baixo do retrato = EM COMBATE. # = lâmina clara, . = contorno escuro (o que é igual em 20 quadros
        // dele em combate, grama e areia; em outros 20 fora de combate: 0% das lâminas). O canto de cima à esquerda do desenho fica em SwordsX, SwordsY.
        public const int SwordsX = 687, SwordsY = 893;
        public static readonly string[] Swords =
        {
            " .",
            " .###..    .###",
            " .####.    ####",
            "   ####...####.",
            "  . ### ..### .",
            "   . ### .##",
            "  ....####..",
            "  #....#### ..#",
            " ##      ##   #",
            " ##  ##. ###  #",
            " .#   #...#   #.",
            "..#   ....    #..",
            "  ##   .     ##",
            " #     .  #    #",
            "# ....     ....",
        };
        // Quadro do alvo: o usuário o moveu em 30/11 (print com "Protetora de Dalaran"): mesmo desenho, deslocado
        // +279 px na horizontal e -74 px na vertical (barra verde x1187-1304 y703; faixa do nome y678-691).
        // Número do nível do mob, relativo ao centro da plaquinha (FullCx, Cy) — medido em 05/12.
        public const int PlateLevelDx0 = 71, PlateLevelDx1 = 87, PlateLevelDy = 5;
        public const int TargetBarLeft = 1187, TargetBarRight = 1304, TargetBarY = 703, TargetBoxY = 710;   // 4.69: TargetBoxY = linha clara da moldura embaixo da barra de vida
        public const int TargetNameX0 = 1186, TargetNameX1 = 1312, TargetNameY0 = 679, TargetNameY1 = 696;   // 1.83: nome dourado no quadro do alvo (print 06/12 22:13)
        public const int TargetBannerX0 = 1191, TargetBannerX1 = 1299, TargetBannerY0 = 683, TargetBannerY1 = 692;
        // 3.42: "Menu do jogo" (ESC) — coluna de botões vermelhos largos no meio da tela (print 09/12 23:41:24: Opções … Voltar ao jogo,
        // x 865–1055, y 360–732). Mede faixas vermelhas que cobrem quase toda a largura do botão (plaquinha de mob é mais estreita).
        public const int GameMenuX0 = 872, GameMenuX1 = 1052, GameMenuY0 = 300, GameMenuY1 = 780;
        // 4.79 (Regra 4): as telas entre cair do servidor e voltar ao mundo, medidas nos quadros do vídeo de 17/12 (caiu 10:48:59, voltou 11:22) e em 2 prints dele.
        // Botões do meio: centrados em x 960. LoginL, LoginR e LoginS = pedaços que ficam dentro de todos eles, dos dois lados do texto (R e S: o mouse pode tapar um).
        // LoginFar = o fim do botão da direita quando o aviso tem dois ("Mais info"/"Ajuda" e "Ok" — lugar tirado do código da interface do WoW, nunca visto num print).
        public const int LoginL0 = 868, LoginL1 = 892, LoginR0 = 1023, LoginR1 = 1038, LoginS0 = 1041, LoginS1 = 1053, LoginFar0 = 1140, LoginFar1 = 1164, LoginY0 = 440, LoginY1 = 760;
        public const int ReconnectY = 538, ReconnectW = 240;         // "Reconectar": vermelho em y 518–558
        public const int LogoutY = 640, LogoutW = 196;               // "Desconectar": NUNCA clicar (apaga a autorização de reconectar)
        public const int NoticeOneLineY = 561;                       // botão do aviso de uma linha; cada linha a mais desce 13,5 px (o aviso é centrado em y 540)
        public const int NoticeX0 = 640, NoticeX1 = 1280, NoticeEdge = 34;   // o texto do aviso; do meio do botão até a borda de baixo da janelinha
        public const int EnterX0 = 850, EnterX1 = 1070, EnterY0 = 980, EnterY1 = 1022;   // "Entrar no mundo": vermelho = pode entrar, cinza = lista carregando
        public const int BackX0 = 20, BackX1 = 190, BackY0 = 1034, BackY1 = 1062;        // "Voltar" (canto de baixo à esquerda)
        // Fileira de debuffs embaixo do quadro do alvo (células de 23 px), mesma posição relativa da 1ª gravação.
        public const int TargetDebuffX0 = TargetBarLeft - 3, TargetDebuffY0 = TargetBarY + 24, TargetDebuffY1 = TargetBarY + 45;
        public const int PetBarLeft = 1086, PetBarRight = 1153, PetBarY = 919;
        // 3.31: barra de conjuração do personagem ("Canalizando", verde) — medida no print de 09/12 20:38 (interior 858–1065, centro y 849)
        public const int CastBarLeft = 858, CastBarRight = 1065, CastBarY = 849;
        // Mana (barra azul embaixo da vida, y868-874) — medida nos prints de 30/11 e 03/12.
        public const int PlayerManaY = 897;   // 3.96: antes 871 (quadro aumentado em 15/12)
        // 4.74 (Regra 102): as duas linhas claras da moldura das barras do personagem (embaixo da vida e embaixo da mana), na metade da esquerda e na da direita
        public const int EdgeMidY = 889, EdgeBaseY = 904, EdgeL0 = 722, EdgeL1 = 800, EdgeR0 = 836, EdgeR1 = 870;
        // 3.41: barras de ação MEDIDAS no print do usuário (barras_inicio.png, 09/12 23:06, 1920x1080): fileira de cima (F1–F4,
        // a-1..a-8) com moldura em y 735–773, fileira de baixo (1..=) em y 780–817; 12 botões, divisórias a cada ~42,3 px,
        // 1º botão centrado em x 684. A busca automática errava a cada Iniciar ("1 barra em 682,752" = pegava a de cima como principal).
        public const int MeasMainX = 684, MeasMainY = 798, MeasTopY = 754, MeasPitch = 42, MeasIcon = 38;
        // Barra roxa de EXP: miolo x384-975, faixa clara em y937 (print de 03/12: cheia até x657 ≈ 46%).
        public const int XpBarLeft = 384, XpBarRight = 975, XpBarY = 937;

        // Action bars: top row and main bar (keys 1..=), icon centres. Defaults from the 1st recording;
        // Vision.LocateBars replaces them with what is on screen (the user moved/resized the bars on 30/11).
        public static int TopRowX = 824, TopRowY = 681, MainRowX = 770, MainRowY = 721, SlotPitch = 33, IconSize = 30, TopCount = 7;
        // Canto do rótulo da tecla (ex. "6", "a-2") a partir do centro do botão, em px de um botão de 37 (print de 07/12):
        // x de -3 a +18, y de -15 a -4.
        public const int LabelX0 = 3, LabelX1 = 18, LabelY0 = 15, LabelY1 = 4;
        // 4.53: canto do número de itens (7x9 px) a partir do centro do botão — print de 21/12: "1" do ALT+7 em x 1111–1117, y 759–767, botão em 1104,754.
        public const int CountDx = 7, CountDy = 5;
        // 1.96: personagem na tela (centro do corpo) e distância da plaquinha até o corpo de um mob perto (print de 07/12:
        // personagem em 958,555; plaquinha do mob colado nele em 1048,478 e o corpo dele em ~1048,555).
        public const int CharX = 960, CharY = 555, PlateBodyDy = 75;

        // Buffs (right anchored), coordinates text under the minimap, combat-log chat frame.
        // 1.66: BuffX0 1100→1500 — no print de 06/12 os buffs dele ficam em x 1605..1670 (cabem mais ~3 à esquerda) e a régua do app vai até 1490.
        public const int BuffX0 = 1150, BuffX1 = 1700, BuffY0 = 0, BuffY1 = 95;   // 3.56: antes 1500..1700 x 0..40 — com 6 buffs a Armadura (1º ícone, x 1464) ficava fora (print 10/12 23:38); agora cabe ~15 ícones e a 2ª fileira
        public const int BuffWarnX0 = 1460;   // 4.71 (Regra 92): o aviso "a janela está cobrindo os buffs" saía em todo Iniciar com a régua, que vai até x 1450 — conta só o lugar dos 6 primeiros
        // 1.93: aviso de perda de controle no meio da tela ("Silenciado / 1,9 segundos" entre duas faixas vermelhas — print de 07/12:
        // faixas de ~190 px, ~60 px uma da outra). Procura numa área larga em volta do centro; tamanhos em pixels de referência.
        public const int LocX0 = 560, LocX1 = 1360, LocY0 = 140, LocY1 = 780, LocMinLine = 140, LocGapMin = 35, LocGapMax = 120;
        // Faixa compacta do app (1.65, uma linha só — régua): à direita do rastreador de objetivos (print de 06/12: termina em x≈265, y≈70) e à esquerda de BuffX0.
        // 3.76 (pedido de 12/12 16:22: "encurtar, às vezes fica em cima do buff" + 3 linhas do Ao vivo): a régua sai do centro e vai
        // para a esquerda — 110..1300 na tela 1920 (antes 430..1490; os buffs crescem da direita para a esquerda a partir de ~1700).
        // Começa depois do farol do NvsBeacon (0..90). Altura fixa em pixels (as letras não encolhem): passo + 3 linhas.
        public const int CompactX1 = 1400, CompactY0 = 2, CompactH = 74;   // 3.77: de novo centralizada, 520..1400 (números em 2 linhas)
        public const int CoordX0 = 1765, CoordX1 = 1850, CoordY0 = 211, CoordY1 = 230;
        // "EXP: 139" roxo grande que sobe em cima do personagem quando o mob morre (prints de 06/12: x 877..1055,
        // y 484..525 em referência; sobe com o tempo — a área vai bem para cima). Cor ~ (145, 0, 125).
        public const int FloatXpX0 = 700, FloatXpX1 = 1220, FloatXpY0 = 280, FloatXpY1 = 600;
        public const int ChatX0 = 1445, ChatX1 = 1780, ChatY0 = 840, ChatY1 = 1058;
        // Para rolagem/cor do saque só o começo das linhas: a dica do WoW (tooltip, ex. "Cardume de Sabichões" no print
        // de 05/12) aparece em cima da ponta direita do chat (x ≥ ~1730) e embaralhava a comparação.
        public const int ChatInkX1 = 1650;
        public const int ChatLootX = 1503;   // 4.64: "Você cria:" acaba em 1498; "Você recebe o saque:" em 1553 (fotos de 21/12)
        // 4.64: a última linha do chat ocupa y 1037..1048. A área ia até 1058 (ChatY1) e a rolagem supõe que a linha nova encosta no fim:
        // com 1 linha nova, a leitura do texto começava 5 pixels abaixo do topo dela.
        public const int ChatInkY1 = 1049;

        // World area searched for hostile nameplates (centre anchored).
        public const int NpX0 = 270, NpX1 = 1650, NpY0 = 60, NpY1 = 655;
        public const int NpWidth = 124;

        // Minimapa (gira com o personagem no WoW do usuário; a seta fica parada apontando para cima).
        public const int MapCx = 1803, MapCy = 119, MapR = 78;
    }

    public static class Vision
    {
        static bool IsBarGreen(int c)
        {
            int r = Frame.R(c), g = Frame.G(c), b = Frame.B(c);
            // 3.22: print de 09/12 — pet com 1.038/1.038 lido como 73%: com o número grande em cima, só a faixa de cima
            // da barra fica à mostra no fim, e ela é um verde mais apagado (4f861e: G 134, R 79) que não passava em G > R+60.
            return g >= 90 && g > b + 50 && g > r * 1.45;
        }

        static bool IsBarBlue(int c)
        {
            int r = Frame.R(c), g = Frame.G(c), b = Frame.B(c);
            return b > 100 && b > 2 * r + 20 && b > g + 50;
        }

        // roxo da EXP (123,58,139 a 80,42,112) e as divisórias mais escuras (44,27,56); no descanso a barra é azul forte (68,95,207).
        // 4.66 (Regra 72; caçada de 22/12 no deserto, de noite): valia "qualquer azul", mas a parte vazia da barra é transparente e a areia de noite
        // é azulada ((28,47,75) por trás da barra, (80,130,199) do lado): com a barra em 36% ele lia 97–100% e a volta virava "Subiu de nível!" (28 em 2h30)
        // 4.76 (Regra 111; foto de 22/12 16:23, neve da Hibérnia): lá a luz é roxa e passa pela parte vazia — (81,67,86), até (92,71,98): com a barra em 2% ele lia de
        // 7 a 100%. O roxo da barra tem o azul 2 vezes ou mais acima do verde, e o vermelho 1,6 vez (medido na barra e nas divisórias); a neve, 1,4 e 1,3
        static bool IsXpPurple(int c)
        {
            int r = Frame.R(c), g = Frame.G(c), b = Frame.B(c);
            return b >= 50 && b >= g + 20 && b >= r && r >= g + 12 && 2 * b >= 3 * g && 4 * r >= 5 * g;
        }
        static bool IsXpRested(int c)
        {
            int r = Frame.R(c), g = Frame.G(c), b = Frame.B(c);
            return b >= 110 && b >= 2 * g && b >= 2 * r;
        }

        // 4.68 (Regra 80; 22/12 03:55:02, com a foto do mesmo descanso): a parte vazia da barra é meio transparente e, de noite, uma faixa clara da areia atrás
        // dela (39,44,58) passou por azul escuro: 35% de mana virou 89% por um instante e o descanso acabou. Na sombra das letras o vermelho vai até 0,51 do
        // azul (356 fotos); no cenário através da barra, de 0,66 para cima. Só corta o que ficou longe do resto (a compressão do vídeo borra a cor perto das letras).
        public static double PlayerMana(Frame f)
        {
            if (f.Held != null) return f.Held[1];
            double v = BarFill(f, Ref.PlayerBarLeft, Ref.PlayerBarRight, Ref.PlayerManaY, IsBarBlue, 2, false); if (v < 0) return v;
            double sure = BarFill(f, Ref.PlayerBarLeft, Ref.PlayerBarRight, Ref.PlayerManaY, IsBarBlue, 3, false);
            return v - sure > 0.08 ? sure : v;
        }

        // 0..1 do nível atual, ou -1 sem barra de EXP.
        public static double XpLevelFill(Frame f)
        {
            int y = f.Y(Ref.XpBarY), x0 = f.X(Ref.XpBarLeft, Anchor.Center), x1 = f.X(Ref.XpBarRight, Anchor.Center);
            // a moldura da barra (bege) logo acima tem que existir, senão não é a barra de EXP
            int frame = 0;
            for (int x = x0; x < x1; x += 8)
            {
                for (int dy = 4; dy <= 6; dy++)
                {
                    int c = f.Get(x, f.Y(Ref.XpBarY) - dy);
                    if (Frame.R(c) > 45 && Frame.R(c) >= Frame.B(c) + 8 && Frame.G(c) >= Frame.B(c) + 3) { frame++; break; }
                }
            }
            if (frame < (x1 - x0) / 8 * 0.6) return -1;
            // a cor do começo diz qual das duas é a barra agora; o cheio é uma faixa só: vai até o primeiro vão largo (o cenário que aparece mais adiante não conta)
            Func<int, bool> fill = null;
            for (int x = x0 - 2; x <= x0 + 3 && fill == null; x++)
                for (int yy = y - 1; yy <= y && fill == null; yy++) { int c = f.Get(x, yy); fill = IsXpPurple(c) ? IsXpPurple : IsXpRested(c) ? IsXpRested : (Func<int, bool>)null; }
            if (fill != null)
            {
                int last = x0, gap = Math.Max(4, f.L(16));
                for (int x = x0; x <= x1 && x - last <= gap; x++)
                    if (fill(f.Get(x, y - 1)) || fill(f.Get(x, y)) || fill(f.Get(x, y + 1))) last = x;
                return Math.Min(1.0, (last - x0 + 1) / (double)(x1 - x0 + 1));
            }
            // 4.54 (Regra 39): sem roxo no começo = nível recém-começado SÓ com a interface na tela; quando o WoW cai, a tela de entrada
            // tem bege na altura da moldura e virava "0%" → "Subiu de nível!" falso
            return PlayerHp(f) >= 0 || PlayerMana(f) >= 0 ? 0 : -1;
        }

        // Fraction (0..1) of a left-to-right health bar, or -1 when the bar is absent.
        public static double BarFill(Frame f, int refLeft, int refRight, int refY) { return BarFill(f, refLeft, refRight, refY, IsBarGreen); }

        public static double BarFill(Frame f, int refLeft, int refRight, int refY, Func<int, bool> IsBarGreen) { return BarFill(f, refLeft, refRight, refY, IsBarGreen, 0, false); }

        // tintEnd: 0 = só a cor forte; 1 = aceita verde escuro no fim; 2 = azul escuro; 3 = azul escuro quase sem vermelho. snapFull: 96%+ vira 100% (barra estreita do pet).
        static double BarFill(Frame f, int refLeft, int refRight, int refY, Func<int, bool> IsBarGreen, int tintEnd, bool snapFull, bool needLeft = true)
        {
            int y = f.Y(refY), x0 = f.X(refLeft, Anchor.Center), x1 = f.X(refRight, Anchor.Center);
            int greenLeft = 0;
            for (int x = x0 - 2; x <= x0 + 3; x++) if (IsBarGreen(f.Get(x, y)) || IsBarGreen(f.Get(x, y - 1))) greenLeft++;
            if (greenLeft == 0 && needLeft) return -1;
            // Bug de 05/12: com o "texto de status" do WoW ligado (1.051 / 1.051 em cima da barra) as letras brancas
            // cortavam a sequência verde e a leitura caía para ~25% (vida, mana e pet). Agora vale o pixel colorido
            // mais à direita em várias linhas da barra (as letras não são verdes/azuis; a parte vazia é escura).
            int last = x0, dy = Math.Max(2, f.L(5));   // barra de vida tem ~11 px (855–865 com centro 860): as linhas da borda quase não têm letra
            // 3.24 (print de 09/12: pet 1.038/1.038 ainda lido como 94–96%): com o número comprido em cima, o fim da barra
            // fica só na sombra das letras — verde escuro (31,53,11). Para achar o FIM vale também essa cor (verde = G bem
            // acima de R e B; a parte vazia é marrom/preta e as letras são cinza, nenhuma passa). Mesma regra para o azul da mana.
            Func<int, bool> tint = c =>
            {
                if (tintEnd == 0) return false;
                int r = Frame.R(c), g = Frame.G(c), b = Frame.B(c);
                return tintEnd >= 2 ? b >= 45 && b > r * 1.5 && b > g * 1.1 && (tintEnd == 2 || b >= 90 || r < b * 0.58) : g >= 45 && g > r * 1.4 && g > b * 1.8;
            };
            for (int x = x1 + 3; x >= x0; x--)
            {
                bool hit = false;
                for (int yy = y - dy; yy <= y + dy && !hit; yy++) { int c = f.Get(x, yy); hit = IsBarGreen(c) || tint(c); }
                if (hit) { last = x; break; }
            }
            double fill = (last - x0 + 1) / (double)(x1 - x0 + 1);
            if (snapFull && fill >= 0.96) fill = 1.0;   // pet: a borda clara do fim fica embaixo das letras — 96%+ é barra cheia
            return Math.Max(0.0, Math.Min(1.0, fill));
        }

        // 3.53 (pedido de 10/12 20:00: "tacando Corrupção uma em cima da outra"): os ícones de debuff NÃO têm tamanho fixo —
        // nos prints de 10/12 20:00 eram 17 px a cada 20 px e às 20:02 21 px a cada 24 px (as células fixas de 23 px erravam
        // do 2º ícone em diante e o 4 "não aparecia no mob"). Agora cada ícone é achado pela BORDA colorida (azul = magia,
        // roxo = maldição, vermelho = sem tipo, verde = veneno) na fileira de cima. Sem borda achada → as células antigas.
        static bool DebuffBorder(int c)
        {
            int r = Frame.R(c), g = Frame.G(c), b = Frame.B(c);
            // 4.66 (Regra 76): azul (0,94,189) = quase sem vermelho; roxo (118,4,169) = mais vermelho que verde. A regra antiga (só "mais azul que o
            // resto") aceitava a areia da noite (62,89,125; em 62 milhões de pixels o vermelho nunca ficou abaixo de 0,31 do azul nem acima do verde):
            // a caixa do 1º ícone começava 5 px antes, ou a fileira inteira virava uma borda só — a Corrupção estava no mob e ele tacava de novo
            // (22/12: 0 vezes em 67 mobs à 01h, 40 em 103 depois que escureceu)
            if (b >= 100 && b > r + 30 && b > g + 20 && (r < 0.27 * b || r > g + 20)) return true;
            if (r >= 120 && g < 0.35 * r && b < 0.45 * r) return true;     // vermelho
            if (g >= 100 && g > r * 1.6 && g > b * 1.6) return true;       // verde
            return false;
        }

        public static List<Rectangle> TargetDebuffBoxes(Frame f)
        {
            var best = new List<Rectangle>();
            int xa = f.X(Ref.TargetDebuffX0, Anchor.Center), xb = f.X(Ref.TargetDebuffX0 + 150, Anchor.Center);
            int ya = f.Y(Ref.TargetDebuffY0 - 6), yb = f.Y(Ref.TargetDebuffY0 + 3);
            int minRun = Math.Max(5, f.L(12)), maxRun = f.L(26);
            for (int y = ya; y <= yb; y++)
            {
                var boxes = new List<Rectangle>();
                int run = 0, start = 0, gap = 0;
                for (int x = xa; x <= xb + 3; x++)
                {
                    bool on = x <= xb && DebuffBorder(f.Get(x, y));
                    if (on) { if (run == 0) start = x; run = x - start + 1; gap = 0; }
                    else if (run > 0 && ++gap > Math.Max(2, f.L(2)))
                    {
                        if (run >= minRun && run <= maxRun)
                        {
                            // confere a borda da esquerda descendo (60%+ da altura colorida)
                            // (o canto é arredondado: a borda da esquerda fica até 3 px antes do começo da linha de cima)
                            int lx = -1;
                            for (int cx = start - 3; cx <= start + 1 && lx < 0; cx++)
                            {
                                int hits = 0, tot = 0;
                                for (int yy = y + 3; yy < y + run - 1; yy++) { tot++; if (DebuffBorder(f.Get(cx, yy))) hits++; }
                                if (tot > 0 && hits >= tot * 0.6) lx = cx;
                            }
                            int w = run + (start - Math.Max(0, lx)) * 2;
                            if (lx >= 0) boxes.Add(new Rectangle(lx, y, w, w));
                        }
                        run = 0; gap = 0;
                    }
                }
                // os ícones ficam em fila, colados (espaço pequeno) e começando no 1º lugar
                if (boxes.Count > 0 && boxes[0].X - xa > f.L(8)) continue;
                for (int i = 1; i < boxes.Count; i++) if (boxes[i].X - boxes[i - 1].Right > f.L(8)) { boxes.RemoveRange(i, boxes.Count - i); break; }
                if (boxes.Count > best.Count) best = boxes;
            }
            // 4.52 (Ao vivo de 21/12 13:35, deserto): as células fixas andam 23 px e os ícones de hoje andam 24 → a 4ª célula pegava a beirada
            // do 3º ícone, a conta dava 4, as bordas certas eram jogadas fora e as assinaturas saíam das células tortas (a Maldição no 3º lugar
            // "não pegou" 6 vezes; a Ruína no 2º ficou no limite). Agora as células andam no passo dos próprios ícones e, se elas veem mais
            // ícones que as bordas, os que faltam entram nesse mesmo passo (no lugar certo), em vez de voltar às células de 23 px.
            if (best.Count > 0 && best[0].Width >= f.L(20))
            {
                int pitch = best.Count >= 2 ? best[1].X - best[0].X : f.L(24), w = best[0].Width;
                int cells = DebuffCells(f, best[0].X, pitch, w, best[0].Y);
                for (int k = best.Count; k < cells; k++) best.Add(new Rectangle(best[0].X + pitch * k, best[0].Y, w, w));
            }
            return best;
        }

        // Quantos ícones de debuff há na fileira embaixo do quadro do alvo (células de ~23 px).
        public static int TargetDebuffCount(Frame f)
        {
            var bx = TargetDebuffBoxes(f);
            return bx.Count > 0 ? bx.Count : DebuffCells(f);   // 3.53
        }
        static int DebuffCells(Frame f)
        {
            return DebuffCells(f, f.X(Ref.TargetDebuffX0, Anchor.Center), f.X(Ref.TargetDebuffX0 + 23, Anchor.Center) - f.X(Ref.TargetDebuffX0, Anchor.Center),
                               f.X(Ref.TargetDebuffX0 + 22, Anchor.Center) - f.X(Ref.TargetDebuffX0, Anchor.Center), f.Y(Ref.TargetDebuffY0), f.Y(Ref.TargetDebuffY1) - f.Y(Ref.TargetDebuffY0));
        }
        // 4.52: células em pixels da tela — começo, passo e largura (as de antes: 23 px de passo, 22 de largura; com as bordas achadas, as delas)
        static int DebuffCells(Frame f, int x0, int pitch, int w, int y0, int h = -1)
        {
            int n = 0; if (h < 0) h = w;
            for (int k = 0; k < 6; k++)
            {
                int xa = x0 + pitch * k, xb = xa + w;
                double sum = 0, sum2 = 0; int m = 0;
                for (int y = y0; y < y0 + h; y++)
                    for (int x = xa; x < xb; x++)
                    {
                        int c = f.Get(x, y);
                        double g = (Frame.R(c) + Frame.G(c) + Frame.B(c)) / 3.0;
                        sum += g; sum2 += g * g; m++;
                    }
                if (m == 0) break;
                double mean = sum / m, sd = Math.Sqrt(Math.Max(0, sum2 / m - mean * mean));
                if (sd > 30 && mean > 40) n++; else break;
            }
            return n;
        }

        // Pixels de nome vermelho (mob hostil) no mundo. Com as barras dos inimigos desligadas (tecla V) o WoW mostra
        // só o nome vermelho pequeno (prints de 06/12: 53 e 221 pixels) — o bot não acha mob nenhum.
        public static int RedNamePixels(Frame f, Rectangle skip)
        {
            int n = 0, step = 1;
            var err = Rectangle.FromLTRB(f.X(700, Anchor.Center), f.Y(100), f.X(1220, Anchor.Center), f.Y(160));
            int x0 = (int)(f.W * 0.05), x1 = (int)(f.W * 0.95), y0 = (int)(f.H * 0.05), y1 = (int)(f.H * 0.60);   // acima do quadro do alvo (faixa vermelha em y 683)
            for (int y = y0; y < y1; y += step)
                for (int x = x0; x < x1; x += step)
                {
                    if (skip.Contains(x, y) || err.Contains(x, y)) continue;   // nem a janela do bot nem o "Fora de alcance"
                    int c = f.Get(x, y);
                    if (Frame.R(c) > 170 && Frame.G(c) < 60 && Frame.B(c) < 60) n++;
                }
            return n;
        }

        // Cor do número do nível na caixinha à direita da plaquinha do mob — o WoW pinta pela dificuldade em relação
        // ao seu nível: cinza (fácil demais), verde, amarelo (parecido), laranja, vermelho (forte / caveira).
        // Medido nos prints de 05/12: "20" verde, "21" amarelo, "18" verde, "13" cinza; dígitos em FullCx+70..+88.
        public enum Difficulty { Unknown, Grey, Green, Yellow, Orange, Red }

        public static Difficulty PlateLevel(Frame f, Nameplate np)
        {
            int x0 = np.FullCx + f.L(Ref.PlateLevelDx0), x1 = np.FullCx + f.L(Ref.PlateLevelDx1);
            int y0 = np.Cy - f.L(Ref.PlateLevelDy), y1 = np.Cy + f.L(Ref.PlateLevelDy);
            var n = new int[6];
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    if (x < 0 || y < 0 || x >= f.W || y >= f.H) continue;
                    int c = f.Get(x, y), r = Frame.R(c), g = Frame.G(c), b = Frame.B(c);
                    int mx = Math.Max(r, Math.Max(g, b)), mn = Math.Min(r, Math.Min(g, b));
                    if (mx < 100) continue;                                         // fundo escuro da caixinha
                    if (mx - mn < 35) n[(int)Difficulty.Grey]++;
                    else if (g > 100 && g > r + 40 && g > b + 40) n[(int)Difficulty.Green]++;
                    else if (r > 140 && g < 0.45 * r && b < 0.45 * r) n[(int)Difficulty.Red]++;
                    else if (r > 150 && g >= 0.45 * r && g < 0.78 * r && b < 0.5 * r) n[(int)Difficulty.Orange]++;
                    else if (r > 120 && g >= 0.78 * r && b < 0.6 * r) n[(int)Difficulty.Yellow]++;
                }
            int best = 0;
            for (int i = 1; i < 6; i++) if (n[i] > n[best]) best = i;
            return best > 0 && n[best] >= 5 ? (Difficulty)best : Difficulty.Unknown;
        }

        // "Assinatura" de cada ícone de debuff embaixo do quadro do alvo: cor relativa (r,g,b / soma) numa grade 3x3
        // do miolo do ícone. Cor relativa aguenta o escurecimento do contador de tempo. Medido no print de 05/12
        // (ícone da mão do 2 em x 1186..1207, y 726..745 de referência): mesmo ícone dá distância ~0,02–0,035,
        // ícones diferentes (fogo do 3 x mão do 2) ~0,09–0,16.
        // 3.17 (pedido de 08/12: "não está lendo os debuffs no mob direito, em específico o 2"): a assinatura antiga
        // (3x3, só a proporção das cores) deixava a Ruína da Agonia e a Maldição da Temeridade a 0,086 uma da outra
        // (o limite era 0,085). Agora: grade 4x4 (mais detalhe) num miolo maior do ícone (sem a borda colorida), ainda cor relativa.
        // No print de 08/12 11:46: 0,15 / 0,23 / 0,31 entre os três ícones (antes 0,086 / 0,20 / 0,21).
        public const int DebuffSigLen = 48;
        const int SigGrid = 4;
        public static List<double[]> TargetDebuffSigs(Frame f) { return TargetDebuffSigs(f, 0); }
        public static List<double[]> TargetDebuffSigs(Frame f, int dx)
        {
            var list = new List<double[]>();
            var bx = TargetDebuffBoxes(f);   // 3.53: pela borda de cada ícone (qualquer tamanho)
            int n = bx.Count > 0 ? bx.Count : TargetDebuffCount(f);
            for (int k = 0; k < n; k++)
            {
                int x0 = f.X(Ref.TargetDebuffX0 + 3 + 23 * k + dx, Anchor.Center), x1 = f.X(Ref.TargetDebuffX0 + 19 + 23 * k + dx, Anchor.Center);
                int y0 = f.Y(Ref.TargetDebuffY0), y1 = f.Y(Ref.TargetDebuffY0 + 16);
                if (bx.Count > 0)
                {
                    // mesmo miolo de antes, proporcional ao ícone: num ícone de 21 px (borda em 1186, 725) era x 1187..1203, y 727..743
                    var b = bx[k]; int sz = b.Width;
                    x0 = b.X + (int)Math.Round(sz * 1 / 21.0) + dx; x1 = b.X + (int)Math.Round(sz * 17 / 21.0) + dx;
                    y0 = b.Y + (int)Math.Round(sz * 2 / 21.0); y1 = b.Y + (int)Math.Round(sz * 18 / 21.0);
                }
                var sig = new double[DebuffSigLen];
                for (int j = 0; j < SigGrid; j++)
                    for (int i = 0; i < SigGrid; i++)
                    {
                        long R = 0, G = 0, B = 0, c = 0;
                        int ya = y0 + (y1 - y0) * j / SigGrid, yb = y0 + (y1 - y0) * (j + 1) / SigGrid;
                        int xa = x0 + (x1 - x0) * i / SigGrid, xb = x0 + (x1 - x0) * (i + 1) / SigGrid;
                        for (int y = ya; y < Math.Max(ya + 1, yb); y++)
                            for (int x = xa; x < Math.Max(xa + 1, xb); x++)
                            { int p = f.Get(x, y); R += Frame.R(p); G += Frame.G(p); B += Frame.B(p); c++; }
                        double t = R + G + B + 1; int o = (j * SigGrid + i) * 3;   // cor relativa: aguenta o escurecimento do contador
                        sig[o] = R / t; sig[o + 1] = G / t; sig[o + 2] = B / t;
                    }
                list.Add(sig);
            }
            return list;
        }

        // Distância entre duas assinaturas: média das 12 células mais parecidas de 16 (ignora o número do tempo por cima).
        public static double SigDist(double[] a, double[] b)
        {
            if (a == null || b == null || a.Length != DebuffSigLen || b.Length != DebuffSigLen) return 9;
            int n = SigGrid * SigGrid, keep = n * 3 / 4;
            var d = new double[n];
            for (int c = 0; c < n; c++)
                d[c] = Math.Abs(a[c * 3] - b[c * 3]) + Math.Abs(a[c * 3 + 1] - b[c * 3 + 1]) + Math.Abs(a[c * 3 + 2] - b[c * 3 + 2]);
            Array.Sort(d);
            double s = 0; for (int c = 0; c < keep; c++) s += d[c];
            return s / keep;
        }

        // First debuff icon slot under the target frame (empty = plain world behind it).
        public static bool TargetHasDebuff(Frame f)
        {
            int x0 = f.X(Ref.TargetDebuffX0, Anchor.Center), x1 = f.X(Ref.TargetDebuffX0 + 22, Anchor.Center), y0 = f.Y(Ref.TargetDebuffY0), y1 = f.Y(Ref.TargetDebuffY1);
            double sum = 0, sum2 = 0; int n = 0;
            for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++)
                {
                    int c = f.Get(x, y);
                    double g = (Frame.R(c) + Frame.G(c) + Frame.B(c)) / 3.0;
                    sum += g; sum2 += g * g; n++;
                }
            if (n == 0) return false;
            double mean = sum / n, sd = Math.Sqrt(Math.Max(0, sum2 / n - mean * mean));
            return sd > 30 && mean > 40;
        }

        // Red WoW error message at the top centre ("O alvo precisa estar na sua frente", "Fora de alcance"...).
        // Acha o aviso de perda de controle: duas faixas vermelhas horizontais (≥ LocMinLine) uma acima da outra.
        // box = o miolo entre elas (ícone + "Silenciado" + segundos).
        public static bool FindLocBanner(Frame f, out Rectangle box)
        {
            box = Rectangle.Empty;
            int x0 = Math.Max(0, f.X(Ref.LocX0, Anchor.Center)), x1 = Math.Min(f.W - 1, f.X(Ref.LocX1, Anchor.Center));
            int y0 = Math.Max(0, f.Y(Ref.LocY0)), y1 = Math.Min(f.H - 1, f.Y(Ref.LocY1));
            int minRun = f.L(Ref.LocMinLine);
            var lines = new List<int[]>();   // y, início, fim
            for (int y = y0; y <= y1; y += 2)
            {
                int run = 0, best = 0, bs = 0, be = 0, start = 0;
                int row = y * f.W;
                for (int x = x0; x <= x1; x++)
                {
                    int c = f.Px[row + x];
                    int r = (c >> 16) & 255, g = (c >> 8) & 255, b = c & 255;
                    if (r > 150 && g < 70 && b < 70 && r > 2.5 * g) { if (run == 0) start = x; run++; if (run > best) { best = run; bs = start; be = x; } }
                    else run = 0;
                }
                if (best >= minRun) lines.Add(new[] { y, bs, be });
            }
            if (lines.Count < 2) return false;
            // agrupa linhas seguidas em faixas
            var bands = new List<int[]>();
            foreach (var l in lines)
            {
                if (bands.Count > 0 && l[0] - bands[bands.Count - 1][1] <= 4) { var b0 = bands[bands.Count - 1]; b0[1] = l[0]; b0[2] = Math.Min(b0[2], l[1]); b0[3] = Math.Max(b0[3], l[2]); }
                else bands.Add(new[] { l[0], l[0], l[1], l[2] });
            }
            for (int i = 0; i + 1 < bands.Count; i++)
            {
                var a = bands[i]; var b = bands[i + 1];
                int gap = b[0] - a[1];
                if (gap < f.L(Ref.LocGapMin) || gap > f.L(Ref.LocGapMax)) continue;
                if (Math.Abs((a[2] + a[3]) / 2 - (b[2] + b[3]) / 2) > f.L(60)) continue;   // uma em cima da outra
                box = Rectangle.FromLTRB(Math.Min(a[2], b[2]), a[1] + 2, Math.Max(a[3], b[3]), b[0] - 1);
                return box.Height > 8;
            }
            return false;
        }

        // 4.69 (Regra 84): a letra do aviso é vermelho puro: de 670 a 980 pontos dela, 600 a 890 têm 3,5 vezes o verde e o azul (138 a 220 no vídeo comprimido); a pedra
        // e a terra vermelhas de Durotar passavam na conta antiga com até 8.110 pontos e, com 3,5 vezes, ficam em 34
        static bool IsWarnRed(int c) { int r = Frame.R(c), g = Frame.G(c), b = Frame.B(c); return r > 150 && g < 75 && b < 80 && r >= 3.5 * Math.Max(g, b); }
        public static bool ErrorText(Frame f)
        {
            int x0 = f.X(760, Anchor.Center), x1 = f.X(1160, Anchor.Center), y0 = f.Y(112), y1 = f.Y(150);
            // 4.60 (Regra 58): sem vermelho bastante na faixa do aviso não há aviso, com ou sem barra de mob — nem procura as barras
            // (a procura olha 820 mil pontos da tela e era feita a cada leitura da luta)
            int any = 0;
            for (int y = y0; y < y1; y++) for (int x = x0; x < x1; x++) if (IsWarnRed(f.Get(x, y))) any++;
            if (any < f.L(110)) return false;
            // 1.96: a barra de vida de um mob longe pode estar na mesma altura do texto (print de 07/12: "O alvo precisa estar
            // à sua frente." do lado da barrinha de um mob). Antes isso fazia o bot ignorar a mensagem inteira; agora só os
            // pixels da barra ficam de fora da conta.
            var plates = FindNameplates(f, false).Where(np => np.Cy >= y0 - 8 && np.Cy <= y1 + 8)
                .Select(np => Rectangle.FromLTRB(np.X0 - f.L(4), np.Cy - f.L(6), Math.Max(np.X1, 2 * np.FullCx - np.X0) + f.L(4), np.Cy + f.L(6))).ToList();
            int red = 0, rowsWithRed = 0, w = x1 - x0; var on = new bool[w * (y1 - y0)];
            for (int y = y0; y < y1; y++)
            {
                int rowRed = 0;
                for (int x = x0; x < x1; x++)
                {
                    if (IsWarnRed(f.Get(x, y)))
                    {
                        bool onPlate = false;
                        foreach (var r in plates) if (r.Contains(x, y)) { onPlate = true; break; }
                        if (!onPlate) { rowRed++; on[(y - y0) * w + x - x0] = true; }
                    }
                }
                red += rowRed; if (rowRed > 0) rowsWithRed++;
            }
            if (red < f.L(110) || rowsWithRed < f.L(8)) return false;
            // 4.76 (Regra 113; foto de 22/12 16:20:53, neve da Hibérnia): mob longe demais para ter barra mostra só o nome, em vermelho e com até 6 linhas de altura. Dois deles
            // em alturas diferentes passavam na conta acima e, sem texto para ler, o bot entende "não estou de frente" e gira no meio da luta. No aviso de verdade a mesma
            // palavra tem de 10 a 14 linhas (8 a 11 no vídeo comprimido)
            return WordHeight(on, w, f.L(7), f.L(2)) >= f.L(8);
        }
        // altura da palavra mais alta: pontos a até dx colunas e dy linhas um do outro são da mesma palavra
        static int WordHeight(bool[] on, int w, int dx, int dy)
        {
            int best = 0; var todo = new Stack<int>();
            for (int i = 0; i < on.Length; i++)
            {
                if (!on[i]) continue;
                int top = i / w, end = top; on[i] = false; todo.Push(i);
                while (todo.Count > 0)
                {
                    int p = todo.Pop(), px = p % w, py = p / w; top = Math.Min(top, py); end = Math.Max(end, py);
                    for (int y = Math.Max(0, py - dy); y <= py + dy && y * w < on.Length; y++)
                        for (int x = Math.Max(0, px - dx); x <= px + dx && x < w; x++)
                            if (on[y * w + x]) { on[y * w + x] = false; todo.Push(y * w + x); }
                }
                best = Math.Max(best, end - top + 1);
            }
            return best;
        }

        // Ângulo (graus, 0..180) que o minimapa girou entre dois quadros, comparando o anel
        // entre r=22 e r=68 (fora da seta do centro e da borda). score = correlação do melhor ângulo.
        public static double MinimapRotation(Frame a, Frame b, out double score)
        {
            int cx = a.X(Ref.MapCx, Anchor.Right), cy = a.Y(Ref.MapCy);
            double r0 = 22 * a.S, r1 = 68 * a.S;
            var pts = new List<double[]>();                       // (r, ang, gray from a)
            for (double r = r0; r <= r1; r += 2 * a.S)
            {
                int n = (int)(2 * Math.PI * r / (2 * a.S));
                for (int k = 0; k < n; k++)
                {
                    double t = 2 * Math.PI * k / n;
                    int c = a.Get(cx + (int)Math.Round(r * Math.Cos(t)), cy + (int)Math.Round(r * Math.Sin(t)));
                    pts.Add(new[] { r, t, (Frame.R(c) + Frame.G(c) + Frame.B(c)) / 3.0 });
                }
            }
            var va = new double[pts.Count];
            for (int i = 0; i < va.Length; i++) va[i] = pts[i][2];
            Normalise(va);
            int bx = b.X(Ref.MapCx, Anchor.Right), by = b.Y(Ref.MapCy);
            double best = -2, bestDeg = 0;
            for (double deg = -180; deg < 180; deg += 1)
            {
                double d = deg * Math.PI / 180;
                var vb = new double[pts.Count];
                for (int i = 0; i < vb.Length; i++)
                {
                    double r = pts[i][0], t = pts[i][1] + d;
                    int c = b.Get(bx + (int)Math.Round(r * Math.Cos(t)), by + (int)Math.Round(r * Math.Sin(t)));
                    vb[i] = (Frame.R(c) + Frame.G(c) + Frame.B(c)) / 3.0;
                }
                Normalise(vb);
                double sc = 0; for (int i = 0; i < va.Length; i++) sc += va[i] * vb[i];
                if (sc > best) { best = sc; bestDeg = deg; }
            }
            score = best;
            return Math.Abs(bestDeg);
        }

        // 3.92 (15/12 15:08: vida lida em 95–99% com a vida real ~26% — em Feralas a grama verde aparece pela parte VAZIA da barra
        // e passava no "verde"; o fim da barra era achado no pixel verde mais à direita, ou seja, na grama). Agora a vida é a
        // sequência CONTÍNUA de colunas da barra a partir da esquerda (buraco de até ~12 px por causa do número em cima), com um
        // verde mais exigente (G ≥ 2× R e 2× B — a barra mede ~40,128,33; a grama que passava ~66,110,57).
        // 4.30 (prints de 19/12 20:37:24 e 20:39:24): o texto de combate do WoW ("Esquiva", dano) passa por cima do COMEÇO da
        // barra e a leitura dizia "sem barra" (527 avisos falsos em 12 logs; a pedra e o Uivo ficavam cegos nesse instante).
        // Com azul na barra de mana (= o quadro está na tela e estou vivo; morto fica 0 nas duas), procura o verde no resto da barra.
        static double HpUnderText(Frame f)
        {
            int my = f.Y(Ref.PlayerManaY), blue = 0;   // o texto pode cobrir o começo das DUAS barras
            int y = f.Y(Ref.PlayerBarY), x0 = f.X(Ref.PlayerBarLeft, Anchor.Center), x1 = f.X(Ref.PlayerBarRight, Anchor.Center);
            int dy = Math.Max(2, f.L(4)), cols = 0;
            for (int x = x0; x <= x1; x++)
            {
                int on = 0;
                for (int yy = y - dy; yy <= y + dy; yy++)
                {
                    int c = f.Get(x, yy); int r = Frame.R(c), g = Frame.G(c), b = Frame.B(c);
                    if (g >= 80 && g <= 190 && g >= 1.6 * r && g >= b + 50) on++;   // o verde da barra (o número de cura é mais claro)
                }
                if (on * 2 >= dy * 2 + 1) cols++;
                if (IsBarBlue(f.Get(x, my)) || IsBarBlue(f.Get(x, my - 2)) || IsBarBlue(f.Get(x, my + 2))) blue++;
            }
            if (cols < Math.Max(6, f.L(8)) || blue < Math.Max(6, f.L(8))) return -1;
            return BarFill(f, Ref.PlayerBarLeft, Ref.PlayerBarRight, Ref.PlayerBarY, IsBarGreen, 1, false, false);   // a mesma conta de sempre, sem exigir o começo
        }

        // 4.74 (Regra 102; foto de 22/12 14:36:12, e mais 18 vezes desde 15/12): logo depois de alguns loots, por ~5 s, o aviso "Você recebeu: …" do WoW para em cima do fim das minhas barras
        // e do começo da do pet: 100% de vida virava 63 a 74%, a mana virava 83 ou 100% (o azul do ícone do item) e o pet "sumia" — o bot achava que estava apanhando e invocava
        // outro pet. O que não muda nunca é a moldura das barras: opaca e da mesma cor em 529 fotos dele (dia, noite, luta, descanso). Metade da esquerda no
        // lugar e a da direita com outra cor = tem alguma coisa na frente; aí vale o que se lia antes (Frame.Held).
        public static bool BarsCovered(Frame f)
        {
            if (Math.Abs(f.S - 1) > 0.001) return false;   // em outra resolução uma linha de 1 px não cai sempre no mesmo lugar
            Func<int, int, int, int, int, int, int> off = (x0, x1, y, r, g, b) =>
            {
                int sr = 0, sg = 0, sb = 0, n = 0, yy = f.Y(y);
                for (int x = f.X(x0, Anchor.Center); x <= f.X(x1, Anchor.Center); x++) { int c = f.Get(x, yy); sr += Frame.R(c); sg += Frame.G(c); sb += Frame.B(c); n++; }
                return Math.Max(Math.Abs(sr / n - r), Math.Max(Math.Abs(sg / n - g), Math.Abs(sb / n - b)));
            };
            int midL = off(Ref.EdgeL0, Ref.EdgeL1, Ref.EdgeMidY, 113, 88, 59), baseL = off(Ref.EdgeL0, Ref.EdgeL1, Ref.EdgeBaseY, 149, 117, 79);   // com a vida baixa a tela pulsa em vermelho e a moldura inteira muda até 6
            int midR = off(Ref.EdgeR0, Ref.EdgeR1, Ref.EdgeMidY, 112, 87, 58), baseR = off(Ref.EdgeR0, Ref.EdgeR1, Ref.EdgeBaseY, 157, 126, 87);
            // 4.76 (Regra 110; 22/12 15:56:54, ao chegar no nível 52): a dica "Você tem pontos de talento não gastos." abre embaixo das barras e só o brilho dela encosta na
            // linha de baixo da moldura (21; a do meio não muda): não cobre barra nenhuma. O aviso de item muda as duas desde que começa a aparecer (10 e 4)
            return midL <= 8 && baseL <= 8 && (midR > midL + 8 || baseR > baseL + 8 && midR > midL + 2);
        }

        public static double PlayerHp(Frame f)
        {
            double v = PlayerHpSeen(f);   // o aviso começa em 63% da barra: abaixo de 60% o que se lê é de verdade
            return f.Held == null || f.Held[0] < 0 || v < 0.6 ? v : Math.Max(0.6, f.Held[0]);
        }
        static double PlayerHpSeen(Frame f)
        {
            double old = BarFill(f, Ref.PlayerBarLeft, Ref.PlayerBarRight, Ref.PlayerBarY, IsBarGreen, 1, false);
            if (old < 0) return HpUnderText(f);
            int y = f.Y(Ref.PlayerBarY), x0 = f.X(Ref.PlayerBarLeft, Anchor.Center), x1 = f.X(Ref.PlayerBarRight, Anchor.Center);
            int dy = Math.Max(2, f.L(5)), maxGap = Math.Max(4, f.L(18)), last = -1, gap = 0;
            for (int x = x0; x <= x1 + 2; x++)
            {
                bool on = false;
                for (int yy = y - dy; yy <= y + dy && !on; yy++)
                {
                    int c = f.Get(x, yy); int r = Frame.R(c), g = Frame.G(c), b = Frame.B(c);
                    on = (g >= 80 && g >= 1.6 * r && g >= 3.5 * b) || (g >= 40 && g >= 1.6 * r && g >= 3 * b && g < 80);   // barra / sombra das letras
                }
                if (on) { last = x; gap = 0; }
                else if (last >= 0 && ++gap > maxGap) break;
                else if (last < 0 && x - x0 > maxGap) break;
            }
            if (last < 0) return old;   // não achou nada com a regra nova: fica a antiga (não piora quem já lia certo)
            double run = Math.Max(0.0, Math.Min(1.0, (last - x0 + 1) / (double)(x1 - x0 + 1)));
            return Math.Min(old, run);   // nunca lê MAIS vida que antes — só corta a grama que inflava a leitura
        }
        public static double TargetHp(Frame f)
        {
            double v = BarFill(f, Ref.TargetBarLeft, Ref.TargetBarRight, Ref.TargetBarY);
            // 4.57 (Regra 48): o começo da barra é procurado com 2 px de folga para a ESQUERDA dela. Com o mob morto (barra vazia) ou sem alvo, o capim
            // ao lado do quadro caía nessa folga e a leitura dava "1% de vida" sem nada verde dentro da barra.
            int x0 = f.X(Ref.TargetBarLeft, Anchor.Center), x1 = f.X(Ref.TargetBarRight, Anchor.Center), y = f.Y(Ref.TargetBarY), dy = Math.Max(2, f.L(5));
            if (v >= 0 && TargetBox(f) == 0 && !TargetBanner(f)) return -1;   // 4.69 (Regra 84): sem alvo, a grama no lugar do quadro dava "vida" (30 a 100%)
            bool ok = v > 1.5 / (x1 - x0 + 1);
            for (int yy = y - dy; yy <= y + dy && v >= 0 && !ok; yy++) ok = IsBarGreen(f.Get(x0, yy));
            return ok ? v : TargetSliver(f) ? 0.01 : -1;
        }
        // 4.72 (Regra 95; 22/12 10:31:48, na Selva Maleva: "66 / 4.364" escrito na barra e o bot disse "Mob morto!"): o começo da barra fica debaixo da moldura e,
        // com menos de ~3% de vida, não sobra verde para ver. O número branco só aparece com o mob vivo (36 fotos dele: 56 a 78 pixels claros; em 189 de mob
        // morto, onde está escrito "Morto" em dourado, no máximo 5). Sem o "texto de status" do WoW ligado não há número: segue a conferência antiga (3.83).
        static bool TargetSliver(Frame f)
        {
            int box = TargetBox(f); if (box == 0 || box < 0 && !TargetBanner(f)) return false;
            int n, white, gold, dark; TargetBarInk(f, out n, out white, out gold, out dark);
            return n > 0 && white * 70 >= n && gold * 100 < n && dark * 10 >= n * 6;
        }
        // o que está escrito dentro da barra de vida do alvo (sem a moldura, que também é dourada): pontos olhados, brancos, dourados e escuros
        static void TargetBarInk(Frame f, out int n, out int white, out int gold, out int dark)
        {
            int x0 = f.X(Ref.TargetBarLeft + 2, Anchor.Center), x1 = f.X(Ref.TargetBarRight - 1, Anchor.Center), y0 = f.Y(Ref.TargetBarY - 6), y1 = Math.Min(f.Y(Ref.TargetBarY + 5), f.Y(Ref.TargetBoxY) - 1);
            n = white = gold = dark = 0;
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    int c = f.Get(x, y), r = Frame.R(c), g = Frame.G(c), b = Frame.B(c); n++;
                    if (Math.Min(r, Math.Min(g, b)) >= 170) white++;
                    else if (r >= 140 && g >= 95 && b <= 0.6 * r && r > g) gold++;
                    else if (Math.Max(r, Math.Max(g, b)) < 80) dark++;
                }
        }
        // 4.69 (Regra 84): o quadro do alvo está na tela? A cor da faixa do nome muda com o chão, porque ela é meio transparente, e chão avermelhado ou grama passavam por
        // quadro de alvo. A moldura não muda: a linha clara embaixo da barra de vida (y 710), com uma escura em cima e outra logo abaixo, saiu igual em 1.677
        // fotos dele com alvo (dia, noite, areia, grama, corpo) e em nenhuma das 889 sem alvo. No mob elite ela é cinza e tem 2 px.
        // 1 = está, 0 = não está, -1 = não sei (em outra resolução uma linha de 1 px não cai sempre no mesmo lugar)
        static int TargetBox(Frame f)
        {
            if (Math.Abs(f.S - 1) > 0.001) return -1;
            int x0 = f.X(Ref.TargetBarLeft + 9, Anchor.Center), x1 = f.X(Ref.TargetBarRight - 8, Anchor.Center), y = f.Y(Ref.TargetBoxY), n = 0, hit = 0;
            for (int x = x0; x <= x1; x += 2)
            {
                n++; int m = Light(f.Get(x, y));
                if (m >= 60 && m >= 1.6 * Light(f.Get(x, y - 1)) && m >= 1.6 * Math.Min(Light(f.Get(x, y + 1)), Light(f.Get(x, y + 2)))) hit++;
            }
            return hit >= 0.7 * n ? 1 : 0;
        }
        static int Light(int c) { return Math.Max(Frame.R(c), Math.Max(Frame.G(c), Frame.B(c))); }

        // 3.31: está canalizando? -1 = sem barra verde de canal; senão quanto falta (1 = começou, 0 = acabando).
        // O canal encolhe da direita para a esquerda e, se o mob bate, pula para a frente — por isso o bot olha a barra.
        static bool IsChannelGreen(int c) { int r = Frame.R(c), g = Frame.G(c), b = Frame.B(c); return g >= 80 && g > b + 40 && g > r * 1.3; }
        // 3.39: barra de conjuração amarela (print 09/12 21:59: "Corrupção 0,3 s"), mesmo lugar da barra de canal
        static bool IsCastGold(int c) { int r = Frame.R(c), g = Frame.G(c), b = Frame.B(c); return r >= 150 && g >= 105 && b < 90 && r >= g && r > b * 2; }
        public static bool Casting(Frame f) { return BarFill(f, Ref.CastBarLeft, Ref.CastBarRight, Ref.CastBarY, IsCastGold, 0, false) >= 0 || ChannelBar(f) >= 0; }
        public static double ChannelBar(Frame f) { return BarFill(f, Ref.CastBarLeft, Ref.CastBarRight, Ref.CastBarY, IsChannelGreen, 0, false); }

        // 4.51 (Regra 29, caçada de 20/12: no nível 50 a vida do pet virou "2.025 / 2.025" e o "2" cobre o COMEÇO da barra nas
        // linhas 918–919 → "sem pet" com a súcubo viva; o bot evocou 16 vezes e gastou as 16 almas). Sem verde no começo, procura a
        // barra nas outras linhas (a faixa de cima, 915–916, fica acima dos números) com o verde da barra (G ≥ 1,6× R e 3,5× B — a
        // grama de Feralas, ~66,110,57, não passa): precisa começar colada na borda esquerda e ter ≥ 4 colunas seguidas.
        public static double PetHp(Frame f)
        {
            if (f.Held != null) return f.Held[2];
            double v = BarFill(f, Ref.PetBarLeft, Ref.PetBarRight, Ref.PetBarY, IsBarGreen, 1, true);
            if (v >= 0) return v;
            int y = f.Y(Ref.PetBarY), x0 = f.X(Ref.PetBarLeft, Anchor.Center), dy = Math.Max(2, f.L(5)), run = 0, first = -1;
            for (int x = x0 - 2; x <= x0 + Math.Max(8, f.L(12)); x++)
            {
                bool on = false;
                for (int yy = y - dy; yy <= y + dy && !on; yy++)
                {
                    int c = f.Get(x, yy), r = Frame.R(c), g = Frame.G(c), b = Frame.B(c);
                    on = g >= 80 && g >= 1.6 * r && g >= 3.5 * b;
                }
                if (on) { if (first < 0) first = x; if (++run >= Math.Max(4, f.L(4))) break; }
                else if (first >= 0) { run = 0; first = -1; }
            }
            if (first < 0 || run < Math.Max(4, f.L(4)) || first > x0 + Math.Max(3, f.L(4))) return -1;
            return BarFill(f, Ref.PetBarLeft, Ref.PetBarRight, Ref.PetBarY, IsBarGreen, 1, true, false);
        }

        // 4.65 (Regra 68): estou em combate? = as espadas cruzadas no retrato. Antes procurava o vermelho piscando na faixa do meu nome, que o quadro
        // novo dele (3.96, 15/12) não tem: dava "não" nos 40 quadros, em luta ou fora dela, e o bot nunca sabia que estava em combate.
        public static bool CombatIcon(Frame f)
        {
            int light = 0, lights = 0, dark = 0, darks = 0;
            for (int j = 0; j < Ref.Swords.Length; j++)
            {
                string row = Ref.Swords[j]; int y = f.Y(Ref.SwordsY + j);
                for (int i = 0; i < row.Length; i++)
                {
                    if (row[i] == ' ') continue;
                    int c = f.Get(f.X(Ref.SwordsX + i, Anchor.Center), y), r = Frame.R(c), g = Frame.G(c), b = Frame.B(c);
                    int min = Math.Min(r, Math.Min(g, b)), max = Math.Max(r, Math.Max(g, b));
                    if (row[i] == '#') { lights++; if (min >= 140 && max - min < 50) light++; }
                    else { darks++; if (max <= 70) dark++; }
                }
            }
            return light >= lights * 0.75 && dark >= darks * 0.55;
        }

        // Hostile target frame banner (dark red) – present even when the bar is empty.
        // 3.42 (09/12 23:41, Planalto Arathi): o capim dourado atrás do quadro do alvo passa na regra da faixa do nome (medido nos
        // prints: 0,98–1,00 SEM alvo) e o ESC sem alvo abria o Menu do jogo. Alvo de verdade = faixa do nome E (barra de vida verde
        // OU a barra vazia escura de um alvo morto). Sem alvo, a linha da barra é chão (escuro em 0–21%; o alvo morto dá 66–70%).
        public static bool TargetFrameReal(Frame f)
        {
            if (!TargetFramePresent(f)) return false;
            if (TargetHp(f) > 0) return true;
            int x0 = f.X(Ref.TargetBarLeft + 2, Anchor.Center), x1 = f.X(Ref.TargetBarRight - 2, Anchor.Center), yc = f.Y(Ref.TargetBarY), dy = f.L(2);
            int n = 0, dark = 0;
            for (int y = yc - dy; y <= yc + dy; y += Math.Max(1, dy))
                for (int x = x0; x <= x1; x += 2)
                {
                    int c = f.Get(x, y); n++;
                    if (Math.Max(Frame.R(c), Math.Max(Frame.G(c), Frame.B(c))) < 45) dark++;
                }
            return n > 0 && dark / (double)n >= 0.45;
        }

        // 3.42: o "Menu do jogo" (ESC) está aberto? Linhas em que 60%+ da largura do botão é vermelho escuro; o menu dá ~12 faixas,
        // a tela de caça no máximo 2 (barras de vida das plaquinhas). Medido nos 39 prints de 09/12.
        public static bool GameMenuOpen(Frame f) { return RedButtons(f, 2.2); }
        // 4.69 (Regra 84): chão avermelhado (Durotar, Orgrimmar, Mil Agulhas) tem o vermelho 2,2 a 3 vezes o resto e pode passar na conta acima; o botão do WoW é vermelho
        // puro (36 a 400 vezes nos prints dele). false = o menu "aberto" pode ser só o chão (o CloseGameMenu confere se o ESC resolveu)
        public static bool GameMenuSure(Frame f) { return RedButtons(f, 4); }
        static bool RedButtons(Frame f, double times)
        {
            int x0 = f.X(Ref.GameMenuX0, Anchor.Center), x1 = f.X(Ref.GameMenuX1, Anchor.Center), y0 = f.Y(Ref.GameMenuY0), y1 = f.Y(Ref.GameMenuY1);
            int step = Math.Max(1, f.L(4)), minRun = Math.Max(2, f.L(4));
            int bands = 0, run = 0;
            for (int y = y0; y <= y1 + 1; y++)
            {
                if (y <= y1 && RedShare(f, y, x0, x1, step, times) >= 0.6) run++;
                else { if (run >= minRun) bands++; run = 0; }
            }
            return bands >= 6;
        }
        // quanto da linha y (0..1) é vermelho "times" vezes mais forte que o verde e o azul
        static double RedShare(Frame f, int y, int x0, int x1, int step, double times)
        {
            int n = 0, hit = 0;
            for (int x = x0; x <= x1; x += step)
            {
                int c = f.Get(x, y), r = Frame.R(c); n++;
                if (r >= 55 && r > times * Frame.G(c) && r > times * Frame.B(c)) hit++;
            }
            return n > 0 ? hit / (double)n : 0;
        }

        // 3.70 (vídeo 21-26-12: 6 de 8 corpos sem loot, "O G não selecionou o corpo (quadro do alvo: não)" e o quadro na tela
        // mostrava o corpo SELECIONADO, "Morto"): na neblina clara a faixa do nome do alvo morto sai rosada (96,50,48) e não passa
        // na regra R ≥ 3×B. Corpo selecionado = faixa avermelhada (R ≥ 1,4×G e R ≥ 1,6×B) + linha da barra escura com o texto
        // dourado "Morto". Medido: corpo 0,83/21/0,93 e 0,84/23/0,93; sem alvo 0/0/0; mob vivo 0,85/0/0,37.
        // 3.86 (MORTE de 15/12 00:18: o bot selecionou a própria Súcubo — faixa do nome AZUL, medido 0,63 — e a 3.81 aceitou
        // como alvo pela barra; ficou 1,5 min girando e "Alvo inválido" enquanto um urso o matava). Faixa do nome azul ou verde =
        // alvo amigo (pet, jogador, NPC amigo): nunca é alvo de ataque.
        public static bool TargetFriendly(Frame f) { double blue, green; FriendBand(f, out blue, out green); return blue + green > 0.30; }
        // 4.30: faixa verde (cenário com grama/neblina, sem quadro do alvo na tela), sem nada da faixa azul do pet nem da vermelha do inimigo
        public static bool TargetGoneGreen(Frame f)
        {
            double blue, green; FriendBand(f, out blue, out green);
            return green > 0.30 && blue < 0.10 && TargetBox(f) != 1 && !TargetFramePresent(f);
        }
        static void FriendBand(Frame f, out double blueF, out double greenF)
        {
            int x0 = f.X(Ref.TargetBannerX0, Anchor.Center), x1 = f.X(Ref.TargetBannerX1, Anchor.Center), y0 = f.Y(Ref.TargetBannerY0), y1 = f.Y(Ref.TargetBannerY1);
            int n = 0, blue = 0, green = 0;
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x += 2)
                {
                    int c = f.Get(x, y); n++;
                    int r = Frame.R(c), g = Frame.G(c), b = Frame.B(c);
                    if (b >= 45 && b >= 1.3 * r && b >= 1.1 * g) blue++;
                    if (g >= 45 && g >= 1.3 * r && g >= 1.2 * b) green++;
                }
            blueF = n > 0 ? blue / (double)n : 0; greenF = n > 0 ? green / (double)n : 0;
        }

        public static bool TargetCorpseFrame(Frame f)
        {
            int x0 = f.X(Ref.TargetBannerX0, Anchor.Center), x1 = f.X(Ref.TargetBannerX1, Anchor.Center), y0 = f.Y(Ref.TargetBannerY0), y1 = f.Y(Ref.TargetBannerY1);
            int n = 0, hit = 0;
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x += 2)
                {
                    int c = f.Get(x, y); n++;
                    int r = Frame.R(c), g = Frame.G(c), b = Frame.B(c);
                    if (r >= 45 && r >= 1.4 * g && r >= 1.6 * b) hit++;
                }
            if (n == 0 || hit / (double)n < 0.35 || TargetBox(f) == 0) return false;
            // 4.72 (Regra 95): a conta do dourado descia até a moldura, que também é dourada: no escuro, TODO alvo com a barra vazia parecia "Morto"
            int m, white, gold, dark; TargetBarInk(f, out m, out white, out gold, out dark);
            return m > 0 && gold >= Math.Max(4, m / 60) && dark / (double)m >= 0.6;
        }

        public static bool TargetFramePresent(Frame f) { return TargetBanner(f) && (TargetBox(f) != 0 || TargetHp(f) > 0); }
        static bool TargetBanner(Frame f)   // a faixa do nome é vermelha (mob inimigo)
        {
            // Bug de 05/12 (print do usuário na floresta): a faixa do nome sai marrom-avermelhada (ex. 84,49,12) com a luz
            // da zona e a regra antiga (R > 2,5×G) dava 0,32 < 0,35 → "Cliquei no mob mas ele não virou alvo" sem parar.
            // Regra nova: R ≥ 1,4×G e R ≥ 3×B. Nos prints com alvo dá 0,67–0,77; sem alvo 0,00; alvo neutro (amarelo, R≈G) não passa.
            int x0 = f.X(Ref.TargetBannerX0, Anchor.Center), x1 = f.X(Ref.TargetBannerX1, Anchor.Center), y0 = f.Y(Ref.TargetBannerY0), y1 = f.Y(Ref.TargetBannerY1);
            int n = 0, hit = 0;
            // 4.76 (Regra 112; fotos de 22/12 16:21, neve da Hibérnia ao sol): a neve clara e roxa passa pela faixa e deixa o azul dela acima da metade do vermelho em metade dos
            // pontos (0,33 com 2×B, 0,74 com 1,4×B): o bot não via o quadro do mob. Com a moldura do quadro à vista não é chão, e a folga do azul pode ser maior
            double blue = TargetBox(f) == 1 ? 1.4 : 2;
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x += 2)
                {
                    int c = f.Get(x, y); n++;
                    int r = Frame.R(c), g = Frame.G(c), b = Frame.B(c);
                    // 3.72: 3×B → 2×B (neblina clara: a faixa sai rosada; ao vivo 0,53–0,56 com 3×B, perto do limite)
                    // 4.53: a areia do deserto (197,142,95: R = 1,39×G e 2,06×B) passava nas duas e virava "quadro do alvo" sem alvo nenhum.
                    // A faixa de verdade é bem mais vermelha (≥ 1,55×G) ou quase sem azul (≥ 2,6×B): igual à regra antiga em 485 imagens.
                    if (r >= 45 && r >= 1.4 * g && r >= blue * b && (r >= 1.55 * g || r >= 2.6 * b)) hit++;
                }
            return n > 0 && hit / (double)n > 0.35;
        }

        static bool IsPlateRed(int c)
        {
            int r = Frame.R(c), g = Frame.G(c), b = Frame.B(c);
            return r >= 45 && r >= 2.2 * Math.Max(g, b) + 12;   // ratio based: survives HDR / colour filters
        }
        // 4.67 (Regra 78): moldura do alvo = (250,248,99), e (214,214,80) na ponta esquerda. Antes valia todo tom claro amarelado, e de dia isso é 20 a 47% da
        // areia do deserto (vermelho 30 a 55 acima do verde; na moldura, 2): a barra de um mob comum em cima dela podia sair como a do alvo. No vídeo
        // comprimido a moldura em cima do verde fica esverdeada (verde até ~45 acima do vermelho): desse lado a folga continua grande
        static bool IsYellow(int c)
        {
            int r = Frame.R(c), g = Frame.G(c), b = Frame.B(c);
            return r > 170 && g > 150 && r - b > 55 && r - g < 30 && g - r < 60;
        }

        // Hostile (red) nameplate health bars in the world view, nearest (lowest on screen) first.
        public static List<Nameplate> FindNameplates(Frame f)
        {
            var l = FindNameplates(f, true);
            if (l.Count > 0) LastPlateTick = Environment.TickCount;
            return l;
        }
        // 4.48: quando (Environment.TickCount) apareceu a última barra de mob — o aviso "aperte V" só vale depois de 2 min sem nenhuma
        public static volatile int LastPlateTick = unchecked(Environment.TickCount - 600000);
        // extras = os consertos da 4.44 (moldura do alvo e ícones de debuff). O ErrorText pede sem eles: ele desconta as barras da conta
        // do vermelho, e com a barra debaixo do "Fora de alcance." achada o próprio aviso seria descontado.
        static List<Nameplate> FindNameplates(Frame f, bool extras)
        {
            int x0 = f.X(Ref.NpX0, Anchor.Center), x1 = f.X(Ref.NpX1, Anchor.Center);
            int y0 = f.Y(Ref.NpY0), y1 = f.Y(Ref.NpY1);
            x0 = Math.Max(0, x0); x1 = Math.Min(f.W - 1, x1);
            // 4.69 (Regra 83): a barra em cima da beirada desta área saía cortada — parecia mob machucado, com o centro até 62 px fora do lugar (37 de 1.641
            // barras nas fotos e no vídeo dele). O vermelho que encosta na beirada é seguido até onde a barra começa ou acaba de verdade.
            int far = f.L(Ref.NpWidth + 12), xa = Math.Max(0, x0 - far), xb = Math.Min(f.W - 1, x1 + far);
            int minRun = f.L(5);
            var runs = new List<int[]>(); // y, xs, xe
            var px = f.Px;
            for (int y = y0; y <= y1; y++)
            {
                int start = -1, lastRed = -1, maxGap = f.L(3), row = y * f.W;
                for (int x = x0; x <= x1 + maxGap + 1 || start >= 0; x++)
                {
                    if (start < 0)   // 4.60 (Regra 58): fora de um trecho vermelho só interessa achar o próximo (a mesma conta de IsPlateRed)
                    {
                        while (x <= x1) { int c = px[row + x], r = (c >> 16) & 255; if (r >= 45) { int g = (c >> 8) & 255, b = c & 255; if (r >= 2.2 * (g > b ? g : b) + 12) break; } x++; }
                        if (x > x1) break;
                        start = lastRed = x;
                        if (x - x0 <= maxGap) for (int k = x - 1, miss = 0; k >= xa && miss <= maxGap; k--) { if (IsPlateRed(px[row + k])) { start = k; miss = 0; } else miss++; }
                        continue;
                    }
                    bool red = x <= xb && IsPlateRed(px[row + x]);
                    if (red) lastRed = x;
                    else if (x - lastRed > maxGap)
                    {
                        if (lastRed - start + 1 >= minRun) runs.Add(new[] { y, start, lastRed });
                        start = -1;
                    }
                }
            }
            // Group runs into blobs (consecutive rows, overlapping x).
            var blobs = new List<List<int[]>>();
            foreach (var r in runs)
            {
                List<int[]> found = null;
                foreach (var b in blobs)
                {
                    var last = b[b.Count - 1];
                    if (r[0] - last[0] <= 2 && r[0] != last[0] && r[1] <= last[2] && r[2] >= last[1]) { found = b; break; }
                }
                if (found != null) found.Add(r); else blobs.Add(new List<int[]> { r });
            }
            var res = new List<Nameplate>();
            int full = f.L(Ref.NpWidth);
            foreach (var blob in blobs)
            {
                var b = blob; int widest = 0;
                foreach (var r in b) widest = Math.Max(widest, r[2] - r[1] + 1);
                var core = b.FindAll(r => r[2] - r[1] + 1 >= 0.6 * widest);
                int h = core[core.Count - 1][0] - core[0][0] + 1;
                if (h < f.L(5) || h > f.L(14)) continue;
                var lefts = core.ConvertAll(r => r[1]); lefts.Sort();
                int medLeft = lefts[lefts.Count / 2];
                int straight = lefts.FindAll(l => Math.Abs(l - medLeft) <= f.L(3)).Count;
                if (straight < 0.7 * lefts.Count) continue;            // bar has a straight left edge
                int minX = medLeft, maxX = 0;
                foreach (var r in core) maxX = Math.Max(maxX, r[2]);
                if (maxX - minX + 1 > full + f.L(8)) continue;          // wider than a nameplate
                b = core;
                int midY = (b[0][0] + b[b.Count - 1][0]) / 2;
                if ((maxX - minX + 1) < 2.5 * h)
                {
                    // damaged bar: the rest of the bar must be the dark "missing health" part
                    int dark = 0, n = 0;
                    for (int x = maxX + 2; x < minX + full - f.L(4); x++)
                    {
                        int c = f.Get(x, midY); n++;
                        if (Frame.R(c) < 45 && Frame.G(c) < 40 && Frame.B(c) < 40) dark++;
                    }
                    if (n < f.L(10) || dark < 0.8 * n) continue;
                }
                // a bar keeps the same width on every row (a selection ring / round icon does not)
                // (one odd row is tolerated: on 30/11 the top row of a dimmed plate started 11 px later)
                var widths = b.ConvertAll(r => r[2] - r[1] + 1); widths.Sort();
                int wMed = widths[widths.Count / 2];
                if (widths.FindAll(w => Math.Abs(w - wMed) <= f.L(6)).Count < 0.75 * widths.Count) continue;
                // the mob name is drawn in light text right above the bar
                int bright = 0;
                for (int y = b[0][0] - f.L(20); y < b[0][0] - f.L(3); y++)
                    for (int x = minX; x < minX + full; x++)
                    {
                        int c = f.Get(x, y);
                        if (Math.Min(Frame.R(c), Math.Min(Frame.G(c), Frame.B(c))) > 130) bright++;
                    }
                if (bright < f.L(12)) continue;
                var np = new Nameplate { X0 = minX, X1 = maxX, Y0 = b[0][0], Y1 = b[b.Count - 1][0] };
                np.FullCx = minX + full / 2;
                np.Cy = (np.Y0 + np.Y1) / 2;
                foreach (int dy in new[] { -4, -3, -2, 2, 3, 4 })
                {
                    int yy = dy < 0 ? np.Y0 + f.L(-dy) * -1 : np.Y1 + f.L(dy);
                    int yel = 0, tot = 0;
                    for (int x = minX + 2; x < minX + full - 2; x += 2) { tot++; if (IsYellow(f.Get(x, yy))) yel++; }
                    if (tot > 0 && yel > 0.6 * tot) np.IsTarget = true;
                }
                // 4.67 (Regra 78): enquanto o mob conjura, a barra de conjuração cobre a linha de baixo da moldura e o alvo deixava de ser o alvo (contava como um
                // 2º mob em mim): vale também a linha da ponta esquerda, 3 px antes do vermelho
                for (int d = 2; d <= 4 && !np.IsTarget; d++)
                {
                    int yel = 0, tot = 0;
                    for (int y = np.Y0 + 1; y < np.Y1; y++) { tot++; if (IsYellow(f.Get(minX - f.L(d), y))) yel++; }
                    if (tot > 0 && yel >= 0.8 * tot) np.IsTarget = true;
                }
                if (!np.IsTarget && (np.FullCx < x0 || np.FullCx > x1)) continue;   // o clique é no centro: fora desta área, só interessa se for o alvo
                if (!np.IsTarget && PlateFill(f, np) < (maxX - minX + 1 < full / 2 ? 0.88 : 0.8)) continue;
                res.Add(np);
            }
            if (!extras) { res.Sort((a, c) => c.Cy.CompareTo(a.Cy)); return res; }
            // 4.77 (Regra 114; foto de 22/12 16:44:58): os botões vermelhos das janelinhas do WoW ("Aceitar", "Cancelar": convite de grupo, duelo, estalagem) passavam por
            // barra de mob. O botão é mais alto (13 px; a barra tem de 5 a 10 em 2.100 fotos dele) e tem letra dentro (7 a 8% dele; na barra comum, menos de 1%)
            res.RemoveAll(n => !n.IsTarget && n.Y1 - n.Y0 + 1 >= f.L(12) && PlateLetters(f, n) >= 0.04);
            // 4.44: ícone de debuff (vermelho, ~16 px) logo acima de uma barra não é outro mob
            res.RemoveAll(n => !n.IsTarget && n.X1 - n.X0 + 1 <= f.L(18) && res.Any(p => p != n && p.Cy - n.Cy >= f.L(18) && p.Cy - n.Cy <= f.L(36)
                && n.X0 >= p.FullCx - full / 2 - f.L(6) && n.X0 <= p.FullCx + full / 2));
            if (!res.Any(n => n.IsTarget)) { var t = TargetPlateByFrame(f, x0, y0, x1, y1); if (t != null) { res.RemoveAll(n => Math.Abs(n.Cy - t.Cy) <= f.L(8) && n.X0 <= t.FullCx + full / 2 && n.X1 >= t.FullCx - full / 2); res.Add(t); } }
            res.Sort((a, c) => c.Cy.CompareTo(a.Cy));
            return res;
        }

        // quanto do retângulo é letra (dourada, branca ou cinza)
        static double PlateLetters(Frame f, Nameplate np)
        {
            int all = 0, ink = 0;
            for (int y = np.Y0; y <= np.Y1; y++) for (int x = np.X0; x <= np.X1; x++) { int c = f.Get(x, y); all++; if (Frame.R(c) >= 110 && Frame.G(c) >= 0.55 * Frame.R(c)) ink++; }
            return all > 0 ? ink / (double)all : 0;
        }

        // 4.69 (Regra 87): em cima da neve as letras do aviso vermelho passavam como barra de mob (28 dos 46 avisos reais dele colados num chão claro), e a copa de
        // uma árvore vermelha também. Na barra de verdade o vermelho é inteiro: 91% do retângulo ou mais nas fotos dele (88% numa barra com outra por cima, 95%
        // nas de mob machucado); nas letras, 41 a 49%.
        static double PlateFill(Frame f, Nameplate np)
        {
            int all = 0, red = 0;
            for (int y = np.Y0; y <= np.Y1; y++) for (int x = np.X0; x <= np.X1; x++) { all++; if (IsPlateRed(f.Get(x, y))) red++; }
            return red / (double)Math.Max(1, all);
        }

        // 4.44: o alvo com pouca vida (a parte vazia é transparente: grama e números de dano aparecem por dentro) ou com o aviso vermelho
        // "Fora de alcance." por cima não passava como barra vermelha. A linha AMARELA de baixo da moldura do alvo continua inteira (a de
        // cima fica atrás do nome): logo acima dela tem a linha clara da barra, vermelho encostado na esquerda e, por cima, o nome claro.
        // Só é procurada quando nenhuma barra de alvo foi achada.
        static Nameplate TargetPlateByFrame(Frame f, int x0, int y0, int x1, int y1)
        {
            int full = f.L(Ref.NpWidth), minRun = (int)(full * 0.75), gapMax = f.L(10); var px = f.Px;
            for (int y = y1; y >= y0; y--)
            {
                int start = -1, last = -1, hits = 0, row = y * f.W;
                for (int x = x0; x <= x1 + gapMax + 1; x++)
                {
                    while (x <= x1)   // 4.60 (Regra 58): a mesma conta de IsFrameYellow, sem chamar uma função por ponto
                    {
                        int c = px[row + x], r = (c >> 16) & 255, g = (c >> 8) & 255;
                        if (r > 130 && g > 120 && r - (c & 255) > 45 && r - g < 30 && g - r < 60)   // 4.67: o 30 era 60 — a areia de dia entrava
                        {
                            if (start < 0)
                            {
                                start = x; hits = 0;
                                if (x - x0 <= gapMax) for (int k = x - 1, miss = 0; k >= 0 && x0 - k <= full && miss <= gapMax; k--) { if (IsFrameYellow(px[row + k])) { start = k; hits++; miss = 0; } else miss++; }   // 4.69 (Regra 83)
                            }
                            last = x; hits++;
                        }
                        else if (start >= 0) break;
                        x++;
                    }
                    if (start < 0 || x - last <= gapMax) continue;
                    int w = last - start + 1;
                    if (w >= minRun && hits >= 0.85 * w) { var np = FrameAt(f, start, last, y, full); if (np != null) return np; }
                    start = -1;
                }
            }
            return null;
        }
        static bool IsFrameYellow(int c)
        {
            int r = Frame.R(c), g = Frame.G(c), b = Frame.B(c);
            return r > 130 && g > 120 && r - b > 45 && r - g < 30 && g - r < 60;
        }
        // y = linha de baixo da moldura, xs..xe = trecho amarelo dela
        static Nameplate FrameAt(Frame f, int xs, int xe, int y, int full)
        {
            int ya = y - f.L(12), yb = y - f.L(3); if (ya < f.L(24)) return null;
            int rows = 0, red = 0, left = int.MaxValue, right = 0;
            for (int yy = ya; yy <= yb; yy++)
            {
                rows++; int rs = -1, re = -1;
                for (int x = xs - f.L(2); x <= xs + f.L(8) && rs < 0; x++) if (IsPlateRed(f.Get(x, yy))) rs = x;
                if (rs < 0) continue;
                for (int x = rs; x <= rs + full && x - Math.Max(re, rs) <= f.L(3); x++) if (IsPlateRed(f.Get(x, yy))) re = x;
                if (re - rs + 1 < 2) continue;
                red++; left = Math.Min(left, rs); right = Math.Max(right, re);
            }
            if (red < 0.6 * rows) return null;
            // o nome do mob em letra clara logo acima (a mesma prova das outras barras)
            int bright = 0;
            for (int yy = ya - f.L(17); yy < ya; yy++)
                for (int x = left; x < left + full; x++)
                {
                    int c = f.Get(x, yy);
                    if (Math.Min(Frame.R(c), Math.Min(Frame.G(c), Frame.B(c))) > 130) bright++;
                }
            if (bright < f.L(40)) return null;
            return new Nameplate { X0 = left, X1 = Math.Min(right, left + full), Y0 = ya, Y1 = yb, FullCx = left + full / 2, Cy = (ya + yb) / 2, IsTarget = true };
        }

        // ---------- icon matching ----------

        public sealed class Tpl
        {
            public int W, H; public double[] V; // mean-removed RGB, normalised
            public static Tpl From(Bitmap bmp, int w, int h, int trim)
            {
                using (var scaled = new Bitmap(w, h, PixelFormat.Format32bppArgb))
                {
                    using (var g = Graphics.FromImage(scaled))
                    {
                        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
                        g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
                        g.DrawImage(bmp, new Rectangle(0, 0, w, h), trim, trim, bmp.Width - 2 * trim, bmp.Height - 2 * trim, GraphicsUnit.Pixel);
                    }
                    var fr = Frame.FromBitmap(scaled, 0, 0);
                    var v = new double[w * h * 3];
                    for (int i = 0; i < w * h; i++) { int c = fr.Px[i]; v[3 * i] = Frame.R(c); v[3 * i + 1] = Frame.G(c); v[3 * i + 2] = Frame.B(c); }
                    Normalise(v);
                    return new Tpl { W = w, H = h, V = v };
                }
            }
        }

        static void Normalise(double[] v)
        {
            double m = 0; foreach (var x in v) m += x; m /= v.Length;
            double s = 0; for (int i = 0; i < v.Length; i++) { v[i] -= m; s += v[i] * v[i]; }
            s = Math.Sqrt(s); if (s < 1e-6) s = 1e-6;
            for (int i = 0; i < v.Length; i++) v[i] /= s;
        }

        public static double Ncc(Frame f, Tpl t, int x, int y)
        {
            var w = new double[t.W * t.H * 3];
            for (int j = 0; j < t.H; j++)
                for (int i = 0; i < t.W; i++)
                {
                    int c = f.Get(x + i, y + j), k = 3 * (j * t.W + i);
                    w[k] = Frame.R(c); w[k + 1] = Frame.G(c); w[k + 2] = Frame.B(c);
                }
            Normalise(w);
            double d = 0; for (int i = 0; i < w.Length; i++) d += w[i] * t.V[i];
            return d;
        }

        // Best match of a template inside a client rectangle (step px), returns score and centre.
        // 4.60 (Regra 57): a nota é a mesma do Ncc, mas a média e o tamanho de cada janela saem de somas já prontas (antes cada um dos ~30 mil
        // lugares copiava e refazia tudo). corner = canto da janela com a melhor nota.
        static double Search(Frame f, Tpl t, int x0, int y0, int x1, int y1, int step, out Point corner)
        {
            double best = -2; corner = Point.Empty;
            x0 = Math.Max(0, x0); y0 = Math.Max(0, y0); x1 = Math.Min(f.W, x1); y1 = Math.Min(f.H, y1);
            int w = x1 - x0, h = y1 - y0, n = t.W * t.H * 3, tw = t.W, th = t.H; if (w < tw || h < th) return best;
            var px = f.Px; var v = t.V; int line = w + 1;
            var sum = new int[line * (h + 1)]; var sq = new long[line * (h + 1)];   // soma e soma dos quadrados de R, G e B de tudo o que fica acima e à esquerda
            for (int y = 0; y < h; y++)
            {
                int o = (y0 + y) * f.W + x0, i = (y + 1) * line + 1, s = 0; long q = 0;
                for (int x = 0; x < w; x++, i++)
                {
                    int c = px[o + x], r = (c >> 16) & 255, g = (c >> 8) & 255, b = c & 255; s += r + g + b; q += r * r + g * g + b * b;
                    sum[i] = sum[i - line] + s; sq[i] = sq[i - line] + q;
                }
            }
            for (int y = 0; y + th <= h; y += step)
                for (int x = 0; x + tw <= w; x += step)
                {
                    int a = y * line + x, d = a + th * line;
                    double m = sum[d + tw] - sum[d] - sum[a + tw] + sum[a], size = Math.Sqrt(Math.Max(0, sq[d + tw] - sq[d] - sq[a + tw] + sq[a] - m * m / n)), dot = 0;
                    for (int j = 0, k = 0; j < th; j++)
                        for (int i = (y0 + y + j) * f.W + x0 + x, e = i + tw; i < e; i++, k += 3) { int c = px[i]; dot += ((c >> 16) & 255) * v[k] + ((c >> 8) & 255) * v[k + 1] + (c & 255) * v[k + 2]; }
                    double score = dot / (size < 1e-6 ? 1e-6 : size);
                    if (score > best) { best = score; corner = new Point(x0 + x, y0 + y); }
                }
            // refine around the best position
            if (step > 1)
            {
                int bx = corner.X, by = corner.Y;
                for (int y = by - step; y <= by + step; y++)
                    for (int x = bx - step; x <= bx + step; x++)
                    {
                        if (x < 0 || y < 0 || x + t.W > f.W || y + t.H > f.H) continue;
                        double s = Ncc(f, t, x, y);
                        if (s > best) { best = s; corner = new Point(x, y); }
                    }
            }
            return best;
        }

        // Buff icon (template made from a buff-sized icon) present in the buff row.
        // 4.60 (Regra 57): procurar o ícone na fileira toda gastava ~330 ms do processador, a cada 3 s fora de luta, com o bot parado esse tempo. Quem
        // chama só pergunta "tem um lugar com nota ≥ 0,6?": olha primeiro onde o ícone estava da última vez; se ali não passar, procura na fileira toda.
        public const double BuffOk = 0.6;
        static readonly Dictionary<Bitmap, Rectangle> buffAt = new Dictionary<Bitmap, Rectangle>();   // ícone → onde estava (canto e tamanho)
        public static double BuffScore(Frame f, Bitmap buffIcon, int refBuffSize)
        {
            int trim = Math.Max(1, buffIcon.Width / 8); Rectangle at; bool known; double best = -2;
            lock (buffAt) known = buffAt.TryGetValue(buffIcon, out at);
            if (known && at.Right <= f.W && at.Bottom <= f.H) { double s = Ncc(f, Tpl.From(buffIcon, at.Width, at.Height, trim), at.X, at.Y); if (s >= BuffOk) return s; }
            foreach (double k in new[] { 0.92, 1.0, 1.08 })
            {
                int sz = Math.Max(8, (int)Math.Round(refBuffSize * f.S * k)) - 2 * f.L(3);
                if (sz < 8) continue;
                Point p;
                double s = Search(f, Tpl.From(buffIcon, sz, sz, trim), f.X(Ref.BuffX0, Anchor.Right), f.Y(Ref.BuffY0), f.X(Ref.BuffX1, Anchor.Right), f.Y(Ref.BuffY1), 2, out p);
                if (s > best) { best = s; at = new Rectangle(p.X, p.Y, sz, sz); }
            }
            if (best >= BuffOk) lock (buffAt) buffAt[buffIcon] = at;
            return best;
        }

        // ---- Action bars located on screen ----
        // Each button has a thin tan frame (~ (100,85,65)); a bar is a row of 12 equally spaced frame tops
        // with the matching bottom edges below (measured on the print of 30/11: tops y734/778, bottoms y771/815,
        // pitch 42, first button x663-700).
        static bool Tan(int c)
        {
            int r = Frame.R(c), g = Frame.G(c), b = Frame.B(c);
            return r >= 75 && r <= 140 && g - r <= -6 && g - r >= -32 && b - g <= -6 && b - g >= -32;
        }

        internal struct BarLine { public int Y, First, Last, Count; public double Pitch, Mid; }

        internal static BarLine? BarLineAt(Frame f, int y)
        {
            // runs of tan pixels (gaps up to 2 px merged)
            var starts = new List<int>(); var ends = new List<int>();
            int runStart = -1, lastTan = -10;
            for (int x = 0; x <= f.W; x++)
            {
                bool t = x < f.W && Tan(f.Px[y * f.W + x]);
                if (t)
                {
                    if (runStart < 0 || x - lastTan > 3) { if (runStart >= 0) { starts.Add(runStart); ends.Add(lastTan); } runStart = x; }
                    lastTan = x;
                }
            }
            if (runStart >= 0) { starts.Add(runStart); ends.Add(lastTan); }
            int minLen = f.L(14), maxLen = f.L(70);
            var sx = new List<int>(); var ex = new List<int>();
            for (int i = 0; i < starts.Count; i++)
            {
                int len = ends[i] - starts[i] + 1;
                if (len >= minLen && len <= maxLen) { sx.Add(starts[i]); ex.Add(ends[i]); }
            }
            // longest chain of equally spaced segments
            BarLine? best = null;
            for (int i = 0; i + 1 < sx.Count; i++)
            {
                double p = sx[i + 1] - sx[i];
                int len0 = ex[i] - sx[i];
                if (p < len0 + 3 || p > 2.2 * len0) continue;
                int n = 1, j = i;
                while (j + 1 < sx.Count && Math.Abs(sx[j + 1] - sx[j] - p) <= 2 && Math.Abs((ex[j + 1] - sx[j + 1]) - len0) <= 4)
                { j++; n++; }
                if (n >= 12 && (best == null || n > best.Value.Count))
                {
                    double pitch = (sx[j] - sx[i]) / (double)(n - 1);
                    double m0 = 0; for (int k = i; k <= j; k++) m0 += (sx[k] + ex[k]) / 2.0 - (k - i) * pitch;
                    best = new BarLine { Y = y, First = sx[i], Last = ex[j], Count = n, Pitch = pitch, Mid = m0 / n };
                }
            }
            return best;
        }

        public struct Bar { public double Cx, Cy, Pitch, Size; public int Count; }

        // Finds the 12-button action bars. Returns them bottom first.
        public static List<Bar> FindBars(Frame f)
        {
            var lines = new List<BarLine>();
            for (int y = (int)(f.H * 0.35); y < f.H; y++)
            {
                var l = BarLineAt(f, y);
                if (l.HasValue) lines.Add(l.Value);
            }
            var bars = new List<Bar>();
            var used = new bool[lines.Count];
            for (int i = 0; i < lines.Count; i++)
            {
                if (used[i]) continue;
                var a = lines[i];
                for (int j = i + 1; j < lines.Count; j++)
                {
                    var b = lines[j];
                    int dy = b.Y - a.Y;
                    if (dy < a.Pitch * 0.7) continue;
                    if (dy > a.Pitch) break;   // 4.71 (Regra 92; 22/12 08:42): era 1,05 — com a borda de cima dos botões de baixo sumida na areia, a borda de baixo da fileira DE CIMA (44 px antes) virava ela: botão de "42 px", 4 px fora do lugar, e o número da pedra não era lido a caçada toda. Botão nunca é mais alto que o passo entre eles
                    if (Math.Abs(b.Mid - a.Mid) > 3 || Math.Abs(b.Pitch - a.Pitch) > 1.5) continue;
                    used[i] = used[j] = true;
                    bars.Add(new Bar { Cx = a.Mid, Cy = (a.Y + b.Y) / 2.0, Pitch = a.Pitch, Size = dy - 2, Count = Math.Min(a.Count, b.Count) });
                    break;
                }
            }
            bars.Sort((p, q) => q.Cy.CompareTo(p.Cy));
            return bars;
        }

        // Updates Ref.* bar positions from the screen. Returns a log line, or null when no bar was found.
        public static string LocateBars(Frame f)
        {
            var bars = FindBars(f);
            if (bars.Count == 0)
            {   // padrão da 1ª gravação (barra principal com moldura contínua)
                Ref.TopRowX = 824; Ref.TopRowY = 681; Ref.MainRowX = 770; Ref.MainRowY = 721; Ref.SlotPitch = 33; Ref.IconSize = 30; Ref.TopCount = 7;
                return null;
            }
            // 4.53: no deserto a areia tem a cor da moldura dos botões e a MESMA barra era achada 2–3 vezes (cy 797,0 · 796,5 · 794,0 no
            // print de 21/12 16:50); a "fileira de cima" virava a de baixo de novo e a tecla ALT+7 (pedra) era lida no botão do "-".
            // Fileira de verdade = pelo menos 0,7 de um botão acima da anterior; a de cima é a vizinha da principal.
            var main = bars[0];
            Bar? topBar = null;
            foreach (var b in bars) { double up = (main.Cy - b.Cy) / main.Pitch; if (up >= 0.7 && up <= 1.6) { topBar = b; break; } }
            Ref.MainRowX = (int)Math.Round(f.RefX((int)Math.Round(main.Cx), Anchor.Center));
            Ref.MainRowY = (int)Math.Round(f.RefY((int)Math.Round(main.Cy)));
            Ref.SlotPitch = (int)Math.Round(main.Pitch / f.S);
            Ref.IconSize = (int)Math.Round(main.Size / f.S);
            if (topBar.HasValue)
            {
                var top = topBar.Value;
                Ref.TopRowX = (int)Math.Round(f.RefX((int)Math.Round(top.Cx), Anchor.Center));
                Ref.TopRowY = (int)Math.Round(f.RefY((int)Math.Round(top.Cy)));
                Ref.TopCount = 12;
            }
            else
            {   // 1.94: a barra de cima (F1–F4, a-1..a-8) fica solta sobre o mundo, sem moldura em cima (print de 07/12):
                // ela é a fileira logo acima da principal, mesmo X, um passo acima. Só serve para ler o rótulo das teclas.
                Ref.TopRowX = Ref.MainRowX;
                Ref.TopRowY = Ref.MainRowY - Ref.SlotPitch;
                Ref.TopCount = 0;
            }
            return string.Format("Barras de ação achadas: {0} barra(s), principal em {1},{2}, ícones de {3} px, fileira de cima em {4},{5}.",
                bars.Count, Ref.MainRowX, Ref.MainRowY, Ref.IconSize, Ref.TopRowX, Ref.TopRowY);
        }

        // 3.41: só aceita a busca se ela bater com o que medi no print dele; senão usa a medida (devolve false)
        // 4.72 (Regra 98): em 133 de 151 inícios a busca só acha a fileira DE CIMA (a borda da de baixo some no chão claro), no lugar de sempre: isso confirma as
        // posições medidas (TopRowSeen), não é "outra coisa".
        public static bool TopRowSeen;
        public static bool CheckBars()
        {
            bool side = Math.Abs(Ref.MainRowX - Ref.MeasMainX) <= 10 && Math.Abs(Ref.SlotPitch - Ref.MeasPitch) <= 4;
            TopRowSeen = side && Math.Abs(Ref.MainRowY - Ref.MeasTopY) <= 8;
            if (side && Math.Abs(Ref.MainRowY - Ref.MeasMainY) <= 8) return true;
            Ref.MainRowX = Ref.MeasMainX; Ref.MainRowY = Ref.MeasMainY; Ref.SlotPitch = Ref.MeasPitch; Ref.IconSize = Ref.MeasIcon;
            Ref.TopRowX = Ref.MeasMainX; Ref.TopRowY = Ref.MeasTopY; Ref.TopCount = 12;
            return false;
        }

        // ---------------- volta ao jogo depois de uma queda (4.79, Regra 4) ----------------
        static bool ButtonRed(int c) { int r = Frame.R(c); return r >= 60 && r > 4 * Frame.G(c) && r > 4 * Frame.B(c); }
        static double ButtonShare(Frame f, int x0, int x1, int y0, int y1)
        {
            int n = 0, hit = 0;
            for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x += 2) { n++; if (ButtonRed(f.Get(x, y))) hit++; }
            return n > 0 ? hit / (double)n : 0;
        }
        // Só serve com a interface do jogo fora da tela (quem chama confere): olha os botões vermelhos do WoW pelo lugar, pelo tamanho e pela largura do texto.
        public static LoginView LoginScreen(Frame f)
        {
            var v = new LoginView();
            int l0 = f.X(Ref.LoginL0, Anchor.Center), l1 = f.X(Ref.LoginL1, Anchor.Center), r0 = f.X(Ref.LoginR0, Anchor.Center), r1 = f.X(Ref.LoginR1, Anchor.Center);
            int s0 = f.X(Ref.LoginS0, Anchor.Center), s1 = f.X(Ref.LoginS1, Anchor.Center), far0 = f.X(Ref.LoginFar0, Anchor.Center), far1 = f.X(Ref.LoginFar1, Anchor.Center);
            int yEnd = f.Y(Ref.LoginY1), top = -1, miss = 0;
            Func<int, int, int, bool> red = (a, b, y) => ButtonShare(f, a, b, y, y) >= 0.7;
            for (int y = f.Y(Ref.LoginY0); y <= yEnd + 4; y++)
            {
                bool on = y <= yEnd && (red(l0, l1, y) ? red(r0, r1, y) || red(s0, s1, y) : red(r0, r1, y) && red(far0, far1, y));
                if (on) { if (top < 0) top = y; miss = 0; continue; }
                if (top < 0 || ++miss <= 2 && y <= yEnd) continue;
                var one = CenterButton(f, top, y - miss, l0, r0);
                top = -1; miss = 0;
                if (one != null) return one;
            }
            // nenhum botão no meio: a tela dos personagens ("Voltar" no canto e "Entrar no mundo" embaixo)
            if (ButtonShare(f, f.X(Ref.BackX0, Anchor.Left), f.X(Ref.BackX1, Anchor.Left), f.Y(Ref.BackY0), f.Y(Ref.BackY1)) < 0.55) return v;
            var enter = Rectangle.FromLTRB(f.X(Ref.EnterX0, Anchor.Center), f.Y(Ref.EnterY0), f.X(Ref.EnterX1, Anchor.Center), f.Y(Ref.EnterY1));
            if (ButtonShare(f, enter.Left, enter.Right, enter.Top, enter.Bottom) >= 0.6) { v.Step = LoginStep.Characters; v.Button = enter; return v; }
            int grey = 0, n = 0;
            for (int y = enter.Top; y <= enter.Bottom; y += 2) for (int x = enter.Left; x <= enter.Right; x += 2)
            {
                int c = f.Get(x, y), hi = Math.Max(Frame.R(c), Math.Max(Frame.G(c), Frame.B(c))), lo = Math.Min(Frame.R(c), Math.Min(Frame.G(c), Frame.B(c)));
                n++; if (hi >= 20 && hi <= 75 && hi - lo <= 12) grey++;
            }
            if (n > 0 && grey / (double)n >= 0.55)
            {
                v.Step = LoginStep.List;
                v.Button = Rectangle.FromLTRB(f.X(Ref.BackX0, Anchor.Left), f.Y(Ref.BackY0), f.X(Ref.BackX1, Anchor.Left), f.Y(Ref.BackY1));
            }
            return v;
        }
        // Um botão vermelho no meio da tela, nas linhas y0..y1. null = não é um botão conhecido
        static LoginView CenterButton(Frame f, int y0, int y1, int from, int to)
        {
            double h = (y1 - y0 + 1) / f.S, cy = (y0 + y1) / 2.0 / f.S;
            if (h < 18 || h > 60) return null;
            Func<int, double> col = x => ButtonShare(f, x, x, y0, y1);
            int edge = Math.Max(3, f.L(4)), far = f.L(170), lo = from, hi = to, gap = -1;
            // dois botões lado a lado: sem vermelho nenhum no meio. O da direita é o "Ok"; o da esquerda abre uma página da internet — nunca clicar
            for (int x = f.X(930, Anchor.Center), a = -1; x <= f.X(1000, Anchor.Center); x++)
                if (col(x) >= 0.05) a = -1;
                else { if (a < 0) a = x; if (x - a + 1 >= f.L(8)) gap = x; }
            bool two = gap >= 0;
            for (int x = from, off = 0; x > from - far && off < edge; x--) { if (col(x) >= 0.15) { lo = x; off = 0; } else off++; }
            for (int x = to, off = 0; x < to + far && off < edge; x++) { if (col(x) >= 0.15) { hi = x; off = 0; } else off++; }
            if (two) lo = gap + 1;
            double w = (hi - lo + 1) / f.S;
            if (w < 150 || w > 330 || !two && Math.Abs((lo + hi) / 2.0 - f.W / 2.0) > f.L(14)) return null;
            var b = Rectangle.FromLTRB(lo, y0, hi, y1);
            if (h >= 34)
            {
                // "Reconectar" e, bem mais embaixo, o "Login" da tela de conta e senha (lugar tirado do código da interface do WoW, nunca visto num print)
                if (two || Math.Abs(w - Ref.ReconnectW) > 24) return null;
                if (Math.Abs(cy - Ref.ReconnectY) <= 10) return new LoginView { Step = LoginStep.Reconnect, Button = b };
                return cy > 660 && cy < 712 ? new LoginView { Step = LoginStep.Password, Button = b } : null;
            }
            if (!two && Math.Abs(cy - Ref.LogoutY) <= 5 && Math.Abs(w - Ref.LogoutW) <= 14) return null;
            // o texto diz qual é: "Ok" tem 28 px, "Cancelar" 90 px
            int t0 = -1, t1 = -1;
            for (int x = b.Left + f.L(6); x <= b.Right - f.L(6); x++)
            {
                int lit = 0;
                for (int y = y0; y <= y1; y++) { int c = f.Get(x, y); if (Frame.R(c) >= 150 && Frame.G(c) >= 120) lit++; }
                if (lit >= 2) { if (t0 < 0) t0 = x; t1 = x; }
            }
            double text = t0 < 0 ? 0 : (t1 - t0 + 1) / f.S;
            if (text >= 14 && text <= 46) return new LoginView { Step = LoginStep.Notice, Button = b };
            if (text < 60) return null;
            return new LoginView { Step = !two && cy < Ref.NoticeOneLineY + 7 ? LoginStep.Connecting : LoginStep.Queue, Button = b };
        }

        // 4.71 (Regra 92): a interface do WoW está na tela? Farol do addon ou uma fileira de 12 bordas de botão. Só as barras não servem: em 11 de 366 fotos
        // da tela com o farol à vista elas não eram achadas, e morrer ali virava "o WoW desconectou" (sem vídeo, sem guardar o lugar perigoso).
        public static bool InterfaceOn(Frame f)
        {
            MapPos p; double fa; if (Beacon.Read(f, out p, out fa)) return true;
            for (int y = (int)(f.H * 0.35); y < f.H; y++) if (BarLineAt(f, y).HasValue) return true;
            return false;
        }

        // Quanto a cena mudou entre dois quadros (média da diferença de brilho numa grade do meio da tela,
        // sem a interface). Andando, o mundo desliza e o número sobe; parado, fica perto do "ruído".
        // As coordenadas do minimapa só mudam de 0,1 em 0,1 (vários passos) — não servem para saber se está andando.
        public static double SceneDiff(Frame a, Frame b)
        {
            if (a == null || b == null || a.W != b.W || a.H != b.H) return 0;
            int x0 = (int)(a.W * 0.22), x1 = (int)(a.W * 0.78), y0 = (int)(a.H * 0.12), y1 = (int)(a.H * 0.62);
            int step = Math.Max(4, a.L(6));
            long sum = 0; int n = 0;
            for (int y = y0; y < y1; y += step)
                for (int x = x0; x < x1; x += step)
                {
                    int c = a.Px[y * a.W + x], d = b.Px[y * b.W + x];
                    int la = Frame.R(c) + Frame.G(c) + Frame.B(c), lb = Frame.R(d) + Frame.G(d) + Frame.B(d);
                    sum += Math.Abs(la - lb); n++;
                }
            return n == 0 ? 0 : sum / (3.0 * n);
        }

        // 1.94: tecla → botão da barra, medido no print do usuário de 07/12:
        // barra de baixo "1".."9","0","-","=" → 0..11; barra de cima "F1".."F4" → 0..3 e "ALT+1".."ALT+8" (rótulo a-1..a-8) → 4..11.
        public static bool KeySlot(string key, out bool topRow, out int index)
        {
            topRow = false; index = -1;
            var k = (key ?? "").Trim().ToUpperInvariant().Replace(" ", "");
            if (k.Length == 0) return false;
            if (k.StartsWith("ALT+") && k.Length == 5 && k[4] >= '1' && k[4] <= '8') { topRow = true; index = 4 + (k[4] - '1'); return true; }
            if (k.Length == 2 && k[0] == 'F' && k[1] >= '1' && k[1] <= '4') { topRow = true; index = k[1] - '1'; return true; }
            if (k.Length != 1) return false;
            char c = k[0];
            if (c >= '1' && c <= '9') index = c - '1';
            else if (c == '0') index = 9;
            else if (c == '-') index = 10;
            else if (c == '=') index = 11;
            return index >= 0;
        }

        // 1.94: o número/rótulo da tecla no canto de cima à direita do botão fica VERMELHO quando a magia não alcança o alvo
        // (print de 07/12: "6" e "a-2" vermelhos, o resto branco). Conta os pixels desse vermelho (204,26,26 — G≈B, bem
        // diferente do vermelho/laranja dos desenhos dos ícones) no canto do rótulo. O bot desconta o que o ícone já tem
        // parado (medido sem alvo), por causa de ícones vermelhos como o a-5.
        public static int LabelRedCount(Frame f, bool topRow, int index)
        {
            var c = SlotCenter(f, topRow, index);
            double k = Ref.SlotPitch / 42.0;  // botões a cada 42 px no print de 07/12 (o botão em si tem 37)
            int x0 = c.X - f.L(Ref.LabelX0 * k), x1 = c.X + f.L(Ref.LabelX1 * k);
            int y0 = c.Y - f.L(Ref.LabelY0 * k), y1 = c.Y - f.L(Ref.LabelY1 * k);
            int red = 0;
            for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++)
                {
                    int p = f.Get(x, y), r = Frame.R(p), g = Frame.G(p), b = Frame.B(p);
                    if (r > 150 && g < 70 && Math.Abs(g - b) <= 10 && r > 3 * g + 60) red++;
                }
            return red;
        }

        // 4.53 (21/12): número pequeno em cima do botão (quantos daquele item restam). O OCR do Windows não lê UM algarismo sozinho
        // (0 de 38 prints com "1"), e sem o número o bot adivinhava pelo brilho se tinha a Pedra de Vida. Aqui a comparação é com o
        // desenho do "0" e do "1" medido nos prints dele (botão ALT+7, 1920x1080, 7x9 pixels, brilho em 16 níveis).
        // Devolve 0, 1 ou -1 (outro número, nada escrito ou não deu para ler).
        static readonly string[] SlotDigits =
        {
            "0ACD700" + "0C00E00" + "6800A00" + "8600900" + "9600960" + "8600900" + "6800B00" + "0D00E00" + "08EE000",
            "00000E0" + "0000EF0" + "000B0E0" + "00000E0" + "00000E0" + "00000E0" + "00000E0" + "00000E0" + "00000E0"
        };
        public static int SlotDigit(Frame f, bool topRow, int index) { double s0, s1; return SlotDigit(f, topRow, index, out s0, out s1); }
        internal static int SlotDigit(Frame f, bool topRow, int index, out double s0, out double s1)
        {
            var c = SlotCenter(f, topRow, index);
            var best = new double[] { -1, -1 };
            var at = new int[2];
            var px = new double[63];
            for (int dy = Ref.CountDy - 2; dy <= Ref.CountDy + 2; dy++)
                for (int dx = Ref.CountDx - 2; dx <= Ref.CountDx + 3; dx++)
                {
                    double mean = 0;
                    for (int i = 0; i < 63; i++)
                    {
                        int p = f.Get(c.X + (int)Math.Round((dx + i % 7) * f.S), c.Y + (int)Math.Round((dy + i / 7) * f.S));
                        px[i] = Math.Min(Frame.R(p), Math.Min(Frame.G(p), Frame.B(p))); if (px[i] < 96) px[i] = 0;   // abaixo disso é o desenho do ícone, não o número branco
                        mean += px[i];
                    }
                    mean /= 63;
                    double var = 0; for (int i = 0; i < 63; i++) var += (px[i] - mean) * (px[i] - mean);
                    if (var < 63 * 30 * 30) continue;   // liso: não tem número aqui
                    for (int d = 0; d < 2; d++)
                    {
                        double tm = 0, tv = 0, cov = 0;
                        for (int i = 0; i < 63; i++) tm += Convert.ToInt32(SlotDigits[d][i].ToString(), 16);
                        tm /= 63;
                        for (int i = 0; i < 63; i++) { double t = Convert.ToInt32(SlotDigits[d][i].ToString(), 16) - tm; tv += t * t; cov += t * (px[i] - mean); }
                        double sc = cov / Math.Sqrt(var * tv);
                        if (sc > best[d]) { best[d] = sc; at[d] = dx * 100 + dy; }
                    }
                }
            s0 = best[0]; s1 = best[1];
            int win = s0 >= s1 ? 0 : 1;
            if (best[win] < 0.88 || best[win] - best[1 - win] < 0.10) return -1;
            // outro algarismo à esquerda ("10", "20", "11") = não é 0 nem 1
            int left = 0;
            for (int y = 0; y < 9; y++)
                for (int x = -7; x <= -2; x++)
                {
                    int p = f.Get(c.X + (int)Math.Round((at[win] / 100 + x) * f.S), c.Y + (int)Math.Round((at[win] % 100 + y) * f.S));
                    if (Math.Min(Frame.R(p), Math.Min(Frame.G(p), Frame.B(p))) >= 170) left++;
                }
            return left >= 4 ? -1 : win;
        }

        public static Point SlotCenter(Frame f, bool topRow, int index)
        {
            int rx = (topRow ? Ref.TopRowX : Ref.MainRowX) + index * Ref.SlotPitch;
            int ry = topRow ? Ref.TopRowY : Ref.MainRowY;
            return new Point(f.X(rx, Anchor.Center), f.Y(ry));
        }
        // 4.72 (Regra 97): a sombra da trava entre magias (GCD) roda nos ícones como um relógio: escurece tudo e clareia a partir do alto, no sentido horário.
        // Mede o brilho do pedaço das 9 horas dos 12 ícones da fileira principal: ele clareia quando 3/4 da trava já passaram.
        public static double[] SweepLook(Frame f)
        {
            var o = new double[12];
            for (int i = 0; i < 12; i++)
            {
                var c = SlotCenter(f, false, i); int n = 0; long s = 0;
                for (int dx = 4; dx <= 13; dx++)
                    for (int dy = -(dx * 2 / 5); dy <= dx * 2 / 5; dy++) { int p = f.Get(c.X - f.L(dx), c.Y + f.L(dy)); s += Math.Max(Frame.R(p), Math.Max(Frame.G(p), Frame.B(p))); n++; }
                o[i] = s / (double)n;
            }
            return o;
        }
        // quanto do brilho cheio (medido sem trava) esse pedaço tem agora: o ícone do meio dos 12, para um botão apagado, piscando ou em recarga própria não enganar
        public static double SweepLight(double[] now, double[] full)
        {
            var l = new List<double>(); for (int i = 0; i < now.Length && i < full.Length; i++) if (full[i] >= 40) l.Add(now[i] / full[i]);
            if (l.Count < 5) return 1;
            l.Sort(); return l[l.Count / 2];
        }

        // Finds the action-bar icon that looks like the given icon. Returns ref coordinates,
        // the best score and the best score of any other slot (to judge ambiguity).
        // Parecença do ícone no lugar marcado (±3 px) — o ícone pode estar fora das 2 barras principais (ex. barrinha F1–F4).
        public static double ScoreAt(Frame f, Bitmap icon, double refX, double refY)
        {
            int inner = f.L(Ref.IconSize - 8);
            var t = Tpl.From(icon, inner, inner, Math.Max(1, icon.Width / 8));
            int cx = f.X((int)Math.Round(refX), Anchor.Center), cy = f.Y((int)Math.Round(refY));
            double best = -2;
            for (int dy = -3; dy <= 3; dy++)
                for (int dx = -3; dx <= 3; dx++)
                    best = Math.Max(best, Ncc(f, t, cx + dx - inner / 2, cy + dy - inner / 2));
            return best;
        }

        public static double FindOnBars(Frame f, Bitmap icon, out PointF refPos, out double second)
        {
            double best = -2; second = -2; refPos = PointF.Empty;
            int inner = f.L(Ref.IconSize - 8);
            var t = Tpl.From(icon, inner, inner, Math.Max(1, icon.Width / 8));
            for (int row = 0; row < 2; row++)
                for (int i = 0; i < (row == 0 ? Ref.TopCount : 12); i++)
                {
                    var c = SlotCenter(f, row == 0, i);
                    double slotBest = -2; PointF slotPos = PointF.Empty;
                    for (int dy = -3; dy <= 3; dy++)
                        for (int dx = -3; dx <= 3; dx++)
                        {
                            double s = Ncc(f, t, c.X + dx - inner / 2, c.Y + dy - inner / 2);
                            if (s > slotBest) { slotBest = s; slotPos = new PointF((float)f.RefX(c.X + dx, Anchor.Center), (float)f.RefY(c.Y + dy)); }
                        }
                    if (slotBest > best) { second = best; best = slotBest; refPos = slotPos; }
                    else if (slotBest > second) second = slotBest;
                }
            return best;
        }

        // Brilho médio e vermelho/verde do ícone de um botão (para ver se a habilidade em loop está ligada:
        // ligada, o ícone pisca vermelho e a animação de recarga gira — medido no 1º vídeo: parado 122 / 0,83,
        // ligado 57–133 / 0,88–1,75).
        public static void IconLook(Frame f, int refX, int refY, out double bright, out double redGreen)
        {
            int cx = f.X(refX, Anchor.Center), cy = f.Y(refY), r = f.L(11);
            double sr = 0, sg = 0, sb = 0; int n = 0;
            for (int y = cy - r; y < cy + r; y++)
                for (int x = cx - r; x < cx + r; x++)
                {
                    int c = f.Get(x, y); sr += Frame.R(c); sg += Frame.G(c); sb += Frame.B(c); n++;
                }
            bright = (sr + sg + sb) / (3.0 * n);
            redGreen = sr / (sg + 1);
        }

        // Brilho do botão inteiro pelo canal mais forte de cada ponto. No da varinha dele (22/12, 8.485 olhadas): parada, 125 cravado; ligada, de 70 a 178.
        public static double IconLight(Frame f, int refX, int refY)
        {
            int cx = f.X(refX, Anchor.Center), cy = f.Y(refY), r = f.L(14), n = 0; long s = 0;
            for (int y = cy - r; y <= cy + r; y += 2)
                for (int x = cx - r; x <= cx + r; x += 2) { int c = f.Get(x, y); s += Math.Max(Frame.R(c), Math.Max(Frame.G(c), Frame.B(c))); n++; }
            return s / (double)n;
        }

        // (G+B)/2R of an action-button icon. Out-of-range tint (red) makes this collapse.
        public static double IconColorRatio(Frame f, int refX, int refY)
        {
            int cx = f.X(refX, Anchor.Center), cy = f.Y(refY), r = f.L(9);
            double sr = 0, sg = 0, sb = 0;
            for (int y = cy - r; y <= cy + r; y++)
                for (int x = cx - r; x <= cx + r; x++)
                {
                    int c = f.Get(x, y); sr += Frame.R(c); sg += Frame.G(c); sb += Frame.B(c);
                }
            return (sg + sb) / (2 * sr + 1);
        }
    }
}
