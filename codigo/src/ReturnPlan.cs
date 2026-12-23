using System;
using System.Drawing;
using System.Linq;
using System.Text;

namespace NvsHunting
{
    // As telas entre a queda do servidor e o mundo (quem reconhece é o Vision.LoginScreen). Notice = aviso com "Ok"; Reconnect = botão "Reconectar"; Connecting = "Conectando" com
    // "Cancelar"; Queue = o mesmo com várias linhas (fila); List = lista de personagens carregando; Characters = "Entrar no mundo" liberado; Password = o WoW pede a senha
    public enum LoginStep { None, Notice, Reconnect, Connecting, Queue, List, Characters, Password }
    public sealed class LoginView
    {
        public LoginStep Step; public Rectangle Button;   // o botão que faz andar (ou o "Cancelar"/"Voltar", para desistir desta tentativa), em pixels do quadro
        public Point Center { get { return new Point(Button.X + Button.Width / 2, Button.Y + Button.Height / 2); } }
    }

    // 4.79 (Regra 4, 22/12): o que fazer em cada tela depois de uma queda do servidor. Só decide: quem lê a tela e clica é o Bot.Reconnect().
    // O tempo t, em segundos, é o que passou com o WoW na frente e o bot sem pausa.
    sealed class ReturnPlan
    {
        public enum Act { Wait, Click, GiveUp }

        const double Stuck = 75, Loading = 300, Blank = 20, TooLong = 3 * 3600;
        static readonly double[] Rest = { 15, 30, 60, 120, 180, 300 };   // de uma tentativa que falhou até a próxima (a última vale para todas as outras)
        const string Gone = "a interface sumiu da tela";
        const string NeedsPassword = "o WoW está pedindo a senha, e eu não digito senha — o \"Reconectar\" só vale por umas 4 h depois do último login";

        public bool Drop;                      // vi o aviso ou o "Reconectar": o servidor caiu (sem isso, foi ele que saiu do jogo)
        public string Say = "A tela do jogo sumiu", Why;   // o passo para o painel; por que desisti
        public string Notice, News;            // o texto do aviso que está na tela; novidade para o Ao vivo (quem mostra apaga)
        LoginStep step, trying;                // a tela de agora; o botão que cliquei e ainda não sei se deu certo
        Point at; int reads, noticeClicks; double since, clicked = -99, backAt = -1;
        readonly double[] next = new double[2]; readonly int[] fails = new int[2];   // 0 = "Reconectar", 1 = "Entrar no mundo"

        public ReturnPlan(double firstWait) { next[0] = firstWait; }

        public string Button { get { return step == LoginStep.Notice ? "Ok" : step == LoginStep.Reconnect ? "Reconectar" : step == LoginStep.Characters ? "Entrar no mundo" : step == LoginStep.List ? "Voltar" : "Cancelar"; } }

        public Act Next(double t, LoginView v, Func<string> readNotice)
        {
            // só vale a mesma tela duas vezes seguidas: na troca de uma para outra o botão aparece pela metade (vídeo de 17/12)
            if (v.Step != step || Math.Abs(v.Center.X - at.X) > 3 || Math.Abs(v.Center.Y - at.Y) > 3)
            { step = v.Step; at = v.Center; since = t; reads = 0; Notice = null; noticeClicks = 0; backAt = -1; }
            double age = t - since; reads++;
            if (t > TooLong) return Give("tentei por 3 h e não consegui voltar");
            if (step == LoginStep.None)
            {
                bool entering = trying == LoginStep.Characters;
                if (Drop && reads == 2) Say = entering ? "Reconectando: carregando o jogo" : "Reconectando: esperando a tela do WoW";
                return age < (!Drop ? Blank : entering ? Loading : Stuck) ? Act.Wait : Give(Drop ? "apareceu uma tela que eu não conheço" : Gone);
            }
            if (reads < 2) return Act.Wait;
            if (step == LoginStep.Notice || step == LoginStep.Reconnect) Drop = true;
            if (!Drop) return Give(Gone);      // lista de personagens sem queda antes: ele saiu do jogo por conta própria
            switch (step)
            {
                case LoginStep.Notice:
                    Say = "Reconectando: aviso do WoW";
                    if (Notice == null)
                    {
                        Notice = readNotice() ?? "";
                        if (Letters(Notice).Contains(Letters("tentativas de conexão demais"))) fails[0] = Rest.Length;   // "Tente novamente em alguns minutos"
                        Failed(t);
                        if ((Why = WhyNot(Notice)) != null) return Act.GiveUp;
                    }
                    if (t - clicked < 3) return Act.Wait;
                    return noticeClicks < 5 ? Act.Click : Give("o aviso do WoW não fecha");
                case LoginStep.Reconnect:
                    if (trying == LoginStep.Reconnect && t - clicked < 5) return Act.Wait;   // o clique ainda está fazendo efeito
                    Failed(t);
                    return Try(t, 0);
                case LoginStep.Connecting:
                    Tell("o WoW está conectando");
                    return age > Stuck && t - clicked > 10 ? Act.Click : Act.Wait;           // travou (22/12 16:00, 14 s até ele mesmo cancelar): "Cancelar" e de novo
                case LoginStep.Queue:
                    Tell("na fila do servidor");
                    return Act.Wait;
                case LoginStep.List:
                    Tell("esperando a lista de personagens");
                    if (trying == LoginStep.Reconnect) trying = LoginStep.None;               // o "Reconectar" deu certo
                    if (age < Stuck) return Act.Wait;
                    return backAt < 0 ? Act.Click : t - backAt < 30 ? Act.Wait : Give("a lista de personagens não abre");
                case LoginStep.Characters:
                    if (trying == LoginStep.Reconnect) trying = LoginStep.None;
                    if (age < 1 || trying == LoginStep.Characters && t - clicked < 10) return Act.Wait;
                    Failed(t);
                    return Try(t, 1);
                default:
                    return age < 3 ? Act.Wait : Give(NeedsPassword);
            }
        }

        public void Clicked(double t)
        {
            clicked = t;
            if (step == LoginStep.Reconnect || step == LoginStep.Characters) trying = step;
            else if (step == LoginStep.Notice) noticeClicks++;
            else if (step == LoginStep.List) backAt = t;
        }

        Act Try(double t, int which)
        {
            string what = which == 1 ? "entrar no mundo" : "tentativa " + (fails[0] + 1);
            if (t < next[which]) { Say = string.Format("Reconectando: {0} em {1:0} s", what, Math.Ceiling(next[which] - t)); return Act.Wait; }
            Say = "Reconectando: " + what;
            return Act.Click;
        }

        void Failed(double t)
        {
            if (trying == LoginStep.None) return;
            int which = trying == LoginStep.Characters ? 1 : 0; double rest = Rest[Math.Min(fails[which]++, Rest.Length - 1)];
            next[which] = t + rest; trying = LoginStep.None;
            News = string.Format("Não consegui {0} — tento de novo em {1:0} s", which == 1 ? "entrar no mundo" : "conectar", rest);
        }

        void Tell(string what) { Say = "Reconectando: " + what; if (reads == 2) News = Say; }
        Act Give(string why) { Why = why; return Act.GiveUp; }

        // Avisos em que não adianta (ou não se deve) tentar de novo. Conferido com os textos oficiais do WoW em pt-BR (22/12): servidor que caiu, em manutenção, cheio
        // ou sem o mundo no ar = tenta de novo. O leitor de texto troca l, i, 1 e | e perde acento e espaço: compara só as letras.
        public static string WhyNot(string notice)
        {
            string s = Letters(notice);
            Func<string[], bool> has = any => any.Any(x => s.Contains(Letters(x)));
            if (has(new[] { "outro lugar" })) return "sua conta entrou no WoW em outro lugar";
            if (has(new[] { "conecte-se novamente", "informações utilizadas", "informações que você inseriu", "senha incorreta" })) return NeedsPassword;
            if (has(new[] { "versão do cliente", "validar a versão" })) return "o WoW precisa ser atualizado: feche o jogo e abra de novo pelo Battle.net";
            if (has(new[] { "suspens", "encerrad", "banid", "bloquead", "bloqueio", "desativad", "restrit", "assinatura", "tempo pré-pago", "tempo de jogo", "modificad", "padrão de acesso", "problema com a sua conta", "conta de jogo", "licença de acesso" }))
                return "o WoW avisou de um problema na conta";
            return null;
        }

        static string Letters(string text)
        {
            var sb = new StringBuilder();
            foreach (char c in (text ?? "").ToLowerInvariant().Normalize(NormalizationForm.FormD))
                if (c == 'l' || c == '1' || c == '|' || c == '!') sb.Append('i');
                else if (c == '0') sb.Append('o');
                else if (char.IsLetter(c)) sb.Append(c);
            return sb.ToString();
        }
    }
}
