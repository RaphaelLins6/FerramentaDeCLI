using Spectre.Console;

namespace ToolManutencao.Commands
{
    public class MenuPrincipal
    {
        private const string Sair = "Sair";

        private readonly Servicos _servicos;

        public MenuPrincipal(Servicos servicos) => _servicos = servicos;

        public void Executar()
        {
            bool windows = OperatingSystem.IsWindows();
            var hardware = new HardwareCommand(_servicos);
            var rede = new RedeCommand(_servicos);

            (string Nome, Action Executar)[] opcoes = windows
                ?
                [
                    ("Diagnóstico Completo", new DiagnosticoCommand(_servicos).Executar),
                    ("Informações e Testes de Hardware", hardware.ExibirMenu),
                    ("Ferramentas de Rede", rede.ExibirMenu),
                    ("Instalar e Atualizar Programas", new ProgramasCommand(_servicos).ExibirMenu),
                    ("Manutenção do Sistema", new ManutencaoCommand(_servicos).ExibirMenu),
                    ("Impressoras", new ImpressoraCommand(_servicos).ExibirMenu),
                    ("Backup e Restauração", new BackupCommand(_servicos).ExibirMenu)
                ]
                :
                [
                    ("Informações do Hardware", hardware.ExibirInformacoesComPausa),
                    ("Ferramentas de Rede", rede.ExibirMenu),
                    ("Limpeza de Sistema (Linux)", new ManutencaoCommand(_servicos).LimparAptComPausa)
                ];

            while (true)
            {
                Tela.Titulo("Ferramenta de Manutenção", Color.Orange1);
                AnsiConsole.MarkupLine($"[grey]Sistema Detectado:[/] [blue]{(windows ? "Windows" : "Linux")}[/] | [grey]Desenvolvido por Raphael Lins[/]\n");

                string escolha = Tela.Escolher("O que deseja fazer hoje?", [.. opcoes.Select(o => o.Nome), Sair]);
                if (escolha == Sair) return;
                opcoes.First(o => o.Nome == escolha).Executar();
            }
        }
    }
}
