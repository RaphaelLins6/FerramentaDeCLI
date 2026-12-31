using System.Diagnostics;
using Spectre.Console;
using ToolManutencao.Models;
using ToolManutencao.Services;

namespace ToolManutencao.Commands
{
    /// <summary>Tela do diagnóstico completo: executa, mostra o resumo e gera o relatório.</summary>
    public class DiagnosticoCommand
    {
        private readonly DiagnosticoService _diagnostico;
        private readonly RelatorioHtmlService _relatorios;
        private readonly ProcessRunner _runner;

        public DiagnosticoCommand(DiagnosticoService diagnostico, RelatorioHtmlService relatorios, ProcessRunner runner)
        {
            _diagnostico = diagnostico;
            _relatorios = relatorios;
            _runner = runner;
        }

        public void Executar()
        {
            AnsiConsole.Clear();
            AnsiConsole.Write(new FigletText("Diagnostico").Centered().Color(Color.Orange1));
            AnsiConsole.MarkupLine("[grey]Somente leitura: nada será alterado no computador.[/]\n");

            var relatorio = AnsiConsole.Status().Start("Iniciando...", ctx =>
                _diagnostico.Executar(etapa => ctx.Status($"Verificando: {Markup.Escape(etapa)}...")));

            MostrarResumo(relatorio);

            if (!Tela.Confirmar("\nGerar o relatório em HTML?", true)) return;

            var atendimento = new DadosAtendimento(
                Perguntar("Cliente"), Perguntar("Técnico"), Perguntar("Serviços realizados"));

            string caminho;
            try
            {
                caminho = _relatorios.Salvar(relatorio, atendimento);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _runner.Registrar($"FALHA   Salvar relatório: {ex.Message}");
                AnsiConsole.MarkupLine($"[red]Não foi possível salvar o relatório:[/] {Markup.Escape(ex.Message)}");
                return;
            }

            _runner.Registrar($"RELATÓRIO salvo em {caminho}");
            AnsiConsole.MarkupLine($"\n[green]Relatório salvo em:[/] {Markup.Escape(caminho)}");
            AnsiConsole.MarkupLine("[grey]Para gerar um PDF, abra no navegador e use Imprimir > Salvar como PDF.[/]");

            if (Tela.Confirmar("Abrir agora?", true)) Abrir(caminho);
        }

        private static void MostrarResumo(RelatorioDiagnostico relatorio)
        {
            var table = new Table().Border(TableBorder.Rounded).AddColumns("Situação", "Item", "Resultado");
            foreach (var item in relatorio.Itens)
            {
                string cor = item.Nivel switch
                {
                    Nivel.Ok => "green",
                    Nivel.Atencao => "yellow",
                    Nivel.Critico => "red",
                    Nivel.Informativo => "blue",
                    _ => "grey"
                };
                table.AddRow($"[{cor}]{RelatorioHtmlService.Rotulo(item.Nivel)}[/]", Markup.Escape(item.Nome), Markup.Escape(item.Valor));
            }
            AnsiConsole.Write(table);
            AnsiConsole.MarkupLine($"[bold]{Markup.Escape(RelatorioHtmlService.Resumo(relatorio))}[/]");
        }

        private static string Perguntar(string campo) =>
            AnsiConsole.Prompt(new TextPrompt<string>($"{campo} [grey](opcional)[/]:").AllowEmpty()).Trim();

        private void Abrir(string caminho)
        {
            try
            {
                // Pelo Explorer, o navegador abre sem herdar a permissão de administrador
                Process.Start("explorer.exe", $"\"{caminho}\"")?.Dispose();
            }
            catch (Exception ex)
            {
                _runner.Registrar($"FALHA   Abrir relatório: {ex.Message}");
                AnsiConsole.MarkupLine("[yellow]Não foi possível abrir. Abra o arquivo manualmente.[/]");
            }
        }
    }
}
