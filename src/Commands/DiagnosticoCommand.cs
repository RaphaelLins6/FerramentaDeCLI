using System.Diagnostics;
using Spectre.Console;
using ToolManutencao.Models;
using ToolManutencao.Services;

namespace ToolManutencao.Commands
{
    /// <summary>Tela do diagnóstico completo: executa, mostra o resumo e gera o relatório.</summary>
    public class DiagnosticoCommand
    {
        private readonly Servicos _servicos;

        public DiagnosticoCommand(Servicos servicos) => _servicos = servicos;

        public void Executar()
        {
            Tela.Titulo("Diagnostico", Color.Orange1);
            AnsiConsole.MarkupLine("[grey]Somente leitura: nada será alterado no computador.[/]\n");
            var relatorio = Diagnosticar();

            if (Tela.Confirmar("\nGerar o relatório em HTML?", true))
            {
                AnsiConsole.MarkupLine("[grey]Os campos abaixo são opcionais.[/]");
                var atendimento = new DadosAtendimento(Tela.Perguntar("Cliente"), Tela.Perguntar("Técnico"), Tela.Perguntar("Serviços realizados"));
                var caminho = Salvar(_servicos.Relatorios, relatorio, atendimento);
                if (caminho != null && Tela.Confirmar("Abrir agora?", true)) Abrir(caminho);
            }
            Tela.Pausar();
        }

        public RelatorioDiagnostico Diagnosticar()
        {
            var relatorio = AnsiConsole.Status().Start("Iniciando...", ctx =>
                _servicos.Diagnostico.Executar(etapa => ctx.Status($"Verificando: {Markup.Escape(etapa)}...")));
            MostrarResumo(relatorio);
            return relatorio;
        }

        /// <returns>O caminho do arquivo, ou nulo se não foi possível salvar.</returns>
        public string? Salvar(RelatorioHtmlService destino, RelatorioDiagnostico relatorio, DadosAtendimento atendimento)
        {
            try
            {
                string caminho = destino.Salvar(relatorio, atendimento);
                _servicos.Runner.Registrar($"RELATÓRIO salvo em {caminho}");
                AnsiConsole.MarkupLine($"\n[green]Relatório salvo em:[/] {Markup.Escape(caminho)}");
                AnsiConsole.MarkupLine("[grey]Para gerar um PDF, abra no navegador e use Imprimir > Salvar como PDF.[/]");
                return caminho;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _servicos.Runner.Registrar($"FALHA   Salvar relatório: {ex.Message}");
                AnsiConsole.MarkupLine($"[red]Não foi possível salvar o relatório:[/] {Markup.Escape(ex.Message)}");
                return null;
            }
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

        private void Abrir(string caminho)
        {
            try
            {
                // Pelo Explorer, o navegador abre sem herdar a permissão de administrador
                Process.Start("explorer.exe", $"\"{caminho}\"")?.Dispose();
            }
            catch (Exception ex)
            {
                _servicos.Runner.Registrar($"FALHA   Abrir relatório: {ex.Message}");
                AnsiConsole.MarkupLine("[yellow]Não foi possível abrir. Abra o arquivo manualmente.[/]");
            }
        }
    }
}
