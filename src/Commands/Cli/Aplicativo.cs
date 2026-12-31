using Spectre.Console;
using Spectre.Console.Cli;

namespace ToolManutencao.Commands.Cli
{
    /// <summary>Modo por comando, para scripts e tarefas agendadas.</summary>
    public static class Aplicativo
    {
        public static int Executar(string[] args, Servicos servicos)
        {
            // Só a leitura de hardware e a ajuda funcionam fora do Windows
            if (!OperatingSystem.IsWindows() && args[0] != "hardware" && !args[0].StartsWith('-'))
            {
                AnsiConsole.MarkupLine("[red]Este comando só funciona no Windows.[/]");
                return 1;
            }

            var app = new CommandApp();
            app.Configure(c =>
            {
                c.SetApplicationName("FerramentaDeManutencao");
                c.SetApplicationVersion(typeof(Aplicativo).Assembly.GetName().Version?.ToString(3) ?? "");
                c.Settings.Registrar.RegisterInstance(servicos);
                c.SetExceptionHandler((ex, _) =>
                {
                    servicos.Runner.Registrar($"FALHA   {string.Join(' ', args)}: {ex}");
                    AnsiConsole.MarkupLine($"[red]Erro:[/] {Markup.Escape(ex.Message)}");
                    return 1;
                });

                c.AddCommand<DiagnosticoCli>("diagnostico").WithDescription("Verifica o computador sem alterar nada").WithExample("diagnostico", "--relatorio", "--cliente", "Maria");
                c.AddCommand<HardwareCli>("hardware").WithDescription("Mostra as informações do hardware");
                c.AddCommand<CacheDnsCli>("cache-dns").WithDescription("Mostra os endereços guardados no cache DNS");
                c.AddCommand<PerfisCli>("perfis").WithDescription("Lista os perfis de instalação");
                c.AddCommand<InstalarCli>("instalar").WithDescription("Instala os programas de um perfil").WithExample("instalar", "--perfil", "escritorio");
                c.AddCommand<AtualizarCli>("atualizar").WithDescription("Atualiza todos os programas pelo winget");
                c.AddCommand<LimparCli>("limpar").WithDescription("Apaga temporários com mais de 24 horas").WithExample("limpar", "--simular");
                c.AddCommand<PontoCli>("ponto-restauracao").WithDescription("Cria um ponto de restauração");
                c.AddCommand<BackupDriversCli>("backup-drivers").WithDescription("Exporta os drivers instalados").WithExample("backup-drivers", "E:\\Backup");
            });
            return app.Run(args);
        }
    }
}
