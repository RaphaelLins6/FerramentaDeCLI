using Spectre.Console;
using ToolManutencao.Services;

namespace ToolManutencao.Commands
{
    /// <summary>Elementos de tela usados por todos os menus.</summary>
    public static class Tela
    {
        public const string Voltar = "Voltar";

        public static void Titulo(string texto, Color cor)
        {
            AnsiConsole.Clear();
            AnsiConsole.Write(new FigletText(texto).Centered().Color(cor));
            AnsiConsole.WriteLine();
        }

        public static string Escolher(string titulo, params string[] opcoes) =>
            AnsiConsole.Prompt(new SelectionPrompt<string>()
                .Title($"[yellow]{titulo}[/]")
                .PageSize(15)
                .UseConverter(Markup.Escape)
                .AddChoices(opcoes));

        /// <summary>Pergunta de sim ou não em português (s/n).</summary>
        public static bool Confirmar(string pergunta, bool padrao = false) =>
            AnsiConsole.Prompt(new ConfirmationPrompt(pergunta)
            {
                Yes = 's',
                No = 'n',
                DefaultValue = padrao,
                InvalidChoiceMessage = "[red]Digite s ou n.[/]"
            });

        public static string Perguntar(string campo) =>
            AnsiConsole.Prompt(new TextPrompt<string>($"{campo}:").AllowEmpty()).Trim().Trim('"');

        public static T Aguardar<T>(string mensagem, Func<T> acao) =>
            AnsiConsole.Status().Start(Markup.Escape(mensagem), _ => acao());

        public static void Pausar()
        {
            AnsiConsole.MarkupLine("\n[grey]Pressione qualquer tecla para voltar...[/]");
            AnsiConsole.Console.Input.ReadKey(true);
        }

        /// <summary>Repete um menu até o usuário escolher "Voltar". Um erro inesperado não fecha a ferramenta.</summary>
        public static void Menu(ProcessRunner runner, string titulo, Color cor, string pergunta, params (string Nome, Action Executar)[] opcoes)
        {
            while (true)
            {
                Titulo(titulo, cor);
                string escolha = Escolher(pergunta, [.. opcoes.Select(o => o.Nome), Voltar]);
                if (escolha == Voltar) return;
                try
                {
                    opcoes.First(o => o.Nome == escolha).Executar();
                }
                catch (Exception ex)
                {
                    runner.Registrar($"FALHA   {escolha}: {ex}");
                    AnsiConsole.MarkupLine($"[red]Erro inesperado:[/] {Markup.Escape(ex.Message)}");
                    MostrarCaminhoLog(runner);
                }
                Pausar();
            }
        }

        public static void MostrarResultado(ProcessRunner runner, ResultadoProcesso resultado, string sucesso, string falha)
        {
            if (resultado.Sucesso)
            {
                AnsiConsole.MarkupLine($"[green]{Markup.Escape(sucesso)}[/]");
                return;
            }
            AnsiConsole.MarkupLine($"[red]{Markup.Escape(falha)}:[/] {Markup.Escape(resultado.Motivo)}");
            MostrarCaminhoLog(runner);
        }

        public static void MostrarCaminhoLog(ProcessRunner runner) =>
            AnsiConsole.MarkupLine($"[grey]Detalhes no log: {Markup.Escape(runner.CaminhoLog)}[/]");

        public static bool MostrarPonto((SituacaoPonto Situacao, string Mensagem) ponto)
        {
            string cor = ponto.Situacao == SituacaoPonto.Falhou ? "red" : "green";
            AnsiConsole.MarkupLine($"[{cor}]Ponto de restauração:[/] {Markup.Escape(ponto.Mensagem)}");
            return ponto.Situacao != SituacaoPonto.Falhou;
        }

        /// <returns>Falso se o usuário desistiu de continuar sem o ponto.</returns>
        public static bool OferecerPonto(PontoRestauracaoService pontos, string motivo)
        {
            if (!Confirmar("Criar um ponto de restauração antes?", true)) return true;
            var ponto = Aguardar("Criando ponto de restauração...", () => pontos.Criar($"Ferramenta de TI: {motivo}"));
            return MostrarPonto(ponto) || Confirmar("Continuar sem o ponto de restauração?");
        }
    }
}
