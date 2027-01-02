using System.ComponentModel;
using Spectre.Console;
using Spectre.Console.Cli;
using ToolManutencao.Models;
using ToolManutencao.Services;

namespace ToolManutencao.Commands.Cli
{
    // Códigos de saída: 0 = sucesso, 1 = falha, 2 = diagnóstico com problema crítico

    public class DiagnosticoCli(Servicos servicos) : Command<DiagnosticoCli.Opcoes>
    {
        public class Opcoes : CommandSettings
        {
            [CommandOption("-r|--relatorio")]
            [Description("Gera o relatório em HTML")]
            public bool Relatorio { get; init; }

            [CommandOption("--saida <PASTA>")]
            [Description("Pasta do relatório (padrão: Documentos\\Relatorios de TI)")]
            public string? Saida { get; init; }

            [CommandOption("--cliente <NOME>")]
            [Description("Nome do cliente no relatório")]
            public string Cliente { get; init; } = "";

            [CommandOption("--tecnico <NOME>")]
            [Description("Nome do técnico no relatório")]
            public string Tecnico { get; init; } = "";

            [CommandOption("--servicos <TEXTO>")]
            [Description("Serviços realizados")]
            public string Servicos { get; init; } = "";
        }

        public override int Execute(CommandContext context, Opcoes opcoes)
        {
            var tela = new DiagnosticoCommand(servicos);
            var relatorio = tela.Diagnosticar();
            if (opcoes.Relatorio || opcoes.Saida != null)
            {
                var destino = opcoes.Saida == null ? servicos.Relatorios : new RelatorioHtmlService(opcoes.Saida);
                if (tela.Salvar(destino, relatorio, new DadosAtendimento(opcoes.Cliente, opcoes.Tecnico, opcoes.Servicos)) == null) return 1;
            }
            return relatorio.Contar(Nivel.Critico) > 0 ? 2 : 0;
        }
    }

    public class HardwareCli(Servicos servicos) : Command
    {
        public override int Execute(CommandContext context)
        {
            new HardwareCommand(servicos).ExibirInformacoes();
            return 0;
        }
    }

    public class CacheDnsCli(Servicos servicos) : Command
    {
        public override int Execute(CommandContext context)
        {
            new RedeCommand(servicos).MostrarCacheDns();
            return 0;
        }
    }

    public class PerfisCli(Servicos servicos) : Command
    {
        public override int Execute(CommandContext context)
        {
            var catalogo = new ProgramasCommand(servicos).Carregar();
            if (catalogo == null) return 1;
            ProgramasCommand.MostrarPerfis(catalogo);
            return 0;
        }
    }

    public class InstalarCli(Servicos servicos) : Command<InstalarCli.Opcoes>
    {
        public class Opcoes : CommandSettings
        {
            [CommandOption("-p|--perfil <NOME>")]
            [Description("Perfil do perfis.json; acentos e maiúsculas não importam")]
            public string Perfil { get; init; } = "";

            public override ValidationResult Validate() =>
                Perfil.Length > 0 ? ValidationResult.Success() : ValidationResult.Error("Informe --perfil. Use \"perfis\" para ver a lista.");
        }

        public override int Execute(CommandContext context, Opcoes opcoes)
        {
            var programas = new ProgramasCommand(servicos);
            var catalogo = programas.Carregar();
            if (catalogo == null) return 1;
            var perfil = CatalogoService.Procurar(catalogo, opcoes.Perfil);
            if (perfil == null)
            {
                AnsiConsole.MarkupLine($"[red]O perfil \"{Markup.Escape(opcoes.Perfil)}\" não existe.[/]");
                ProgramasCommand.MostrarPerfis(catalogo);
                return 1;
            }
            return programas.Instalar(CatalogoService.ProgramasDoPerfil(catalogo, perfil)) == 0 ? 0 : 1;
        }
    }

    public class AtualizarCli(Servicos servicos) : Command
    {
        public override int Execute(CommandContext context) => new ProgramasCommand(servicos).AtualizarTudo() ? 0 : 1;
    }

    public class LimparCli(Servicos servicos) : Command<LimparCli.Opcoes>
    {
        public class Opcoes : CommandSettings
        {
            [CommandOption("--simular")]
            [Description("Só mostra o que seria apagado")]
            public bool Simular { get; init; }
        }

        public override int Execute(CommandContext context, Opcoes opcoes)
        {
            var tela = new ManutencaoCommand(servicos);
            if (tela.MostrarPrevia() > 0 && !opcoes.Simular) tela.LimparTemporarios();
            return 0;
        }
    }

    public class PontoCli(Servicos servicos) : Command
    {
        public override int Execute(CommandContext context) =>
            Tela.MostrarPonto(servicos.Pontos.Criar("Ferramenta de TI: ponto manual")) ? 0 : 1;
    }

    public class BackupDriversCli(Servicos servicos) : Command<BackupDriversCli.Opcoes>
    {
        public class Opcoes : CommandSettings
        {
            [CommandArgument(0, "<DESTINO>")]
            [Description("Pasta onde os drivers serão salvos")]
            public string Destino { get; init; } = "";

            public override ValidationResult Validate() =>
                BackupService.ValidarDestino(Destino, [], 0) is string problema ? ValidationResult.Error(problema) : ValidationResult.Success();
        }

        public override int Execute(CommandContext context, Opcoes opcoes) =>
            new BackupCommand(servicos).ExportarDrivers(opcoes.Destino) ? 0 : 1;
    }
}
