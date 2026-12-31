using Spectre.Console;

namespace ToolManutencao.Commands
{
    public class ImpressoraCommand
    {
        private readonly Servicos _servicos;

        public ImpressoraCommand(Servicos servicos) => _servicos = servicos;

        public void ExibirMenu() => Tela.Menu(_servicos.Runner, "Impressoras", Color.Purple, "Selecione a opção desejada:",
            ("Listar Impressoras", Listar),
            ("Limpar Fila de Impressão", LimparFila),
            ("Reiniciar Serviço de Impressão", Reiniciar));

        private void Listar()
        {
            var impressoras = Tela.Aguardar("Lendo as impressoras...", _servicos.Impressoras.Listar);
            if (impressoras.Count == 0)
            {
                AnsiConsole.MarkupLine("[yellow]Nenhuma impressora encontrada.[/] O serviço de impressão pode estar parado.");
                return;
            }
            var table = new Table().Border(TableBorder.Rounded).AddColumns("Impressora", "Padrão", "Situação", "Na fila");
            foreach (var i in impressoras)
                table.AddRow(Markup.Escape(i.Nome), i.Padrao ? "Sim" : "", i.Offline ? "[yellow]Offline[/]" : "[green]Disponível[/]", i.Documentos.ToString());
            AnsiConsole.Write(table);
        }

        private void LimparFila()
        {
            AnsiConsole.MarkupLine("[yellow]Todos os documentos na fila, de todas as impressoras deste computador, serão cancelados.[/]");
            if (!Tela.Confirmar("Limpar a fila?")) return;
            var (resultado, apagados, presos) = Tela.Aguardar("Limpando a fila...", _servicos.Impressoras.LimparFila);
            Tela.MostrarResultado(_servicos.Runner, resultado, $"Fila limpa: {apagados} arquivo(s) apagado(s).", "Não foi possível limpar a fila");
            if (presos > 0) AnsiConsole.MarkupLine($"[yellow]{presos} arquivo(s) em uso não foram apagados.[/]");
        }

        private void Reiniciar() =>
            Tela.MostrarResultado(_servicos.Runner, Tela.Aguardar("Reiniciando o serviço...", _servicos.Impressoras.ReiniciarSpooler),
                "Serviço de impressão reiniciado.", "Não foi possível reiniciar o serviço");
    }
}
