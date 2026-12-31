using Spectre.Console;

namespace ToolManutencao.Commands
{
    public static class Tela
    {
        /// <summary>Pergunta de sim ou não em português (s/n).</summary>
        public static bool Confirmar(string pergunta, bool padrao = false) =>
            AnsiConsole.Prompt(new ConfirmationPrompt(pergunta)
            {
                Yes = 's',
                No = 'n',
                DefaultValue = padrao,
                InvalidChoiceMessage = "[red]Digite s ou n.[/]"
            });
    }
}
