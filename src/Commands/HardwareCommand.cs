using Spectre.Console;
using ToolManutencao.Models;
using ToolManutencao.Services;

namespace ToolManutencao.Commands
{
    public class HardwareCommand
    {
        private readonly Servicos _servicos;

        public HardwareCommand(Servicos servicos) => _servicos = servicos;

        public void ExibirMenu() => Tela.Menu(_servicos.Runner, "Hardware", Color.Yellow, "Selecione a opção desejada:",
            ("Informações do Hardware", ExibirInformacoes),
            ("Saúde dos Discos (S.M.A.R.T)", ExibirSaudeDiscos),
            ("Saúde da Memória RAM", ExibirSaudeRam));

        public void ExibirInformacoesComPausa()
        {
            ExibirInformacoes();
            Tela.Pausar();
        }

        public void ExibirInformacoes()
        {
            var table = new Table().Border(TableBorder.Rounded).AddColumns("[bold blue]Componente[/]", "[bold blue]Detalhes[/]");
            foreach (var (componente, detalhes) in Tela.Aguardar("Lendo hardware...", _servicos.Hardware.LerHardware))
                table.AddRow(componente, Markup.Escape(detalhes));
            AnsiConsole.Write(table);
        }

        private void ExibirSaudeDiscos()
        {
            var discos = Tela.Aguardar("Lendo os discos...", _servicos.Hardware.LerDiscos);
            if (discos.Count == 0)
            {
                AnsiConsole.MarkupLine("[yellow]Nenhum disco detectado.[/]");
                return;
            }

            var table = new Table().Border(TableBorder.Rounded)
                .AddColumns("Modelo", "Tamanho", "Situação", "Setores realocados", "Temperatura", "Horas de uso");
            foreach (var disco in discos)
            {
                string situacao = DiagnosticoService.AvaliarDisco(disco).Nivel switch
                {
                    Nivel.Ok => "[green]Sem alertas[/]",
                    Nivel.Atencao => "[yellow]Atenção[/]",
                    Nivel.Critico => "[red]FALHA IMINENTE[/]",
                    _ => "[grey]Não informada[/]"
                };
                // Ausência de leitura não é o mesmo que zero
                string setores = disco.SetoresRealocados switch
                {
                    null => "[yellow]Não disponível[/]",
                    0 => "[green]0[/]",
                    _ => $"[red]{disco.SetoresRealocados}[/]"
                };
                table.AddRow(Markup.Escape(disco.Modelo), disco.Tamanho, situacao, setores,
                    disco.Temperatura is int graus ? $"{graus} °C" : "-", disco.HorasDeUso is long horas ? $"{horas:N0}" : "-");
            }
            AnsiConsole.Write(table);

            if (discos.Any(d => d.SetoresRealocados == null))
                AnsiConsole.MarkupLine("[grey]\"Não disponível\": o disco não informa esse contador ao Windows (comum em NVMe e USB) ou falta permissão de administrador.[/]");
            AnsiConsole.MarkupLine("[grey]Setores realocados são áreas com defeito físico que o disco substituiu. Se o número passar de 0 e continuar subindo, faça backup imediatamente.[/]");
        }

        private void ExibirSaudeRam()
        {
            var pentes = Tela.Aguardar("Lendo a memória...", HardwareService.LerPentes);
            var table = new Table().Border(TableBorder.Rounded).AddColumns("Slot", "Capacidade", "Velocidade", "Situação");
            foreach (var (banco, gb, velocidade) in pentes)
                table.AddRow(Markup.Escape(banco), $"{gb} GB", velocidade, "[blue]Detectada[/]");
            AnsiConsole.Write(table);

            int erros = _servicos.Eventos.Contar("Microsoft-Windows-WHEA-Logger", "Level=1 or Level=2 or Level=3");
            AnsiConsole.MarkupLine(erros == 0
                ? $"[green]Nenhum erro de hardware (WHEA) registrado nos últimos {EventosService.Dias} dias.[/]"
                : $"[red]{EventosService.Formatar(erros)} erro(s) de hardware (WHEA) nos últimos {EventosService.Dias} dias.[/] [grey]Podem vir da RAM, da CPU ou de placas PCIe.[/]");
            AnsiConsole.MarkupLine("[grey]\"Detectada\" significa apenas que a placa-mãe reconheceu o pente. Só um teste de memória confirma se há defeito.[/]\n");

            if (!Tela.Confirmar("Abrir o Diagnóstico de Memória do Windows? (exige reiniciar o computador)")) return;
            AnsiConsole.MarkupLine("[grey]Salve seus trabalhos: a janela do Windows pergunta se deseja reiniciar agora ou depois.[/]");
            Tela.MostrarResultado(_servicos.Runner, _servicos.Runner.ExecutarInterativo("mdsched.exe"), "Janela do Windows encerrada.", "O diagnóstico não foi concluído");
        }
    }
}
