using Spectre.Console;
using ToolManutencao.Models;
using ToolManutencao.Services;

namespace ToolManutencao.Commands
{
    public class BackupCommand
    {
        private const double Gb = 1024.0 * 1024 * 1024;

        private readonly Servicos _servicos;

        public BackupCommand(Servicos servicos) => _servicos = servicos;

        public void ExibirMenu() => Tela.Menu(_servicos.Runner, "Backup", Color.Aqua, "Selecione a opção desejada:",
            ("Backup dos Arquivos do Usuário", CopiarArquivos),
            ("Backup dos Drivers", () => { if (PerguntarDestino() is string d) ExportarDrivers(d); }),
            ("Backup das Redes Wi-Fi", ExportarWifi),
            ("Restaurar Drivers", RestaurarDrivers),
            ("Restaurar Redes Wi-Fi", RestaurarWifi));

        private void CopiarArquivos()
        {
            var perfis = BackupService.LerPerfis();
            string nome = Tela.Escolher("De qual usuário?", [.. perfis.Select(p => p.Nome), Tela.Voltar]);
            var perfil = perfis.FirstOrDefault(p => p.Nome == nome);
            if (perfil == null) return;
            if (!perfil.Carregado)
                AnsiConsole.MarkupLine("[yellow]Este usuário não está conectado. Se ele usa OneDrive, entre na conta dele e rode de novo, senão as pastas sincronizadas ficam de fora.[/]");

            var pastas = Tela.Aguardar("Calculando o tamanho...", () =>
                BackupService.LerPastas(perfil).Select(p => (Pasta: p, Bytes: BackupService.CalcularTamanho(p.Caminho))).ToList());
            long total = pastas.Sum(p => p.Bytes);

            var table = new Table().Border(TableBorder.Rounded).AddColumns("Pasta", "Local", "Tamanho");
            foreach (var (pasta, bytes) in pastas)
                table.AddRow(pasta.Nome, Markup.Escape(pasta.Caminho), $"{bytes / Gb:N2} GB");
            AnsiConsole.Write(table);
            AnsiConsole.MarkupLine($"Total: [blue]{total / Gb:N2} GB[/]");
            AnsiConsole.MarkupLine("[yellow]Não entram: outras pastas, e-mails do Outlook, senhas e favoritos dos navegadores e arquivos de programas. Copie-os à parte antes de formatar.[/]\n");

            var destino = PerguntarDestino(pastas.Select(p => p.Pasta.Caminho), total);
            if (destino == null) return;
            if (pastas.Any(p => string.Equals(Path.GetPathRoot(p.Pasta.Caminho), Path.GetPathRoot(destino), StringComparison.OrdinalIgnoreCase))
                && !Tela.Confirmar("[yellow]O destino fica na mesma unidade dos arquivos e se perde se ela for formatada ou falhar.[/] Continuar?")) return;

            destino = Path.Combine(destino, BackupService.NomeDaPasta(perfil.Nome));
            int falhas = 0;
            foreach (var (pasta, _) in pastas)
            {
                var resultado = Tela.Aguardar($"Copiando {pasta.Nome}...", () => _servicos.Backup.CopiarPasta(pasta, destino));
                Tela.MostrarResultado(_servicos.Runner, resultado, $"{pasta.Nome}: copiado.", $"{pasta.Nome}: nem tudo foi copiado");
                if (!resultado.Sucesso) falhas++;
            }
            AnsiConsole.MarkupLine(falhas == 0
                ? $"\n[green]Backup concluído em:[/] {Markup.Escape(destino)}"
                : $"\n[red]Backup incompleto: {falhas} pasta(s) com falha.[/] Confira o log antes de formatar. Destino: {Markup.Escape(destino)}");
            AnsiConsole.MarkupLine("[grey]Abra alguns arquivos da cópia para conferir antes de formatar.[/]");
        }

        public bool ExportarDrivers(string destino)
        {
            destino = Path.Combine(destino, BackupService.NomeDaPasta("Drivers"));
            var resultado = Tela.Aguardar("Exportando os drivers...", () => _servicos.Backup.ExportarDrivers(destino));
            Tela.MostrarResultado(_servicos.Runner, resultado, $"Drivers salvos em: {destino}", "Nem todos os drivers foram exportados");
            return resultado.Sucesso;
        }

        private void ExportarWifi()
        {
            AnsiConsole.MarkupLine("[yellow]As senhas das redes ficam legíveis nos arquivos. Guarde-os em local seguro e apague depois de restaurar.[/]");
            if (!Tela.Confirmar("Continuar?") || PerguntarDestino() is not string destino) return;
            destino = Path.Combine(destino, BackupService.NomeDaPasta("WiFi"));
            var (resultado, redes) = _servicos.Backup.ExportarWifi(destino);
            if (resultado.Sucesso && redes == 0) AnsiConsole.MarkupLine("[yellow]Nenhuma rede Wi-Fi salva neste computador.[/]");
            else Tela.MostrarResultado(_servicos.Runner, resultado, $"{redes} rede(s) salva(s) em: {destino}", "Não foi possível exportar as redes");
        }

        private void RestaurarDrivers()
        {
            if (PerguntarOrigem("*.inf", SearchOption.AllDirectories) is not string origem) return;
            AnsiConsole.MarkupLine("[yellow]Use apenas drivers exportados deste mesmo modelo de computador.[/]");
            if (!Tela.Confirmar("Instalar os drivers dessa pasta?") || !Tela.OferecerPonto(_servicos.Pontos, "restaurar drivers")) return;
            Tela.MostrarResultado(_servicos.Runner, Tela.Aguardar("Instalando os drivers...", () => _servicos.Backup.RestaurarDrivers(origem)),
                "Drivers restaurados. Reinicie o computador.", "Nem todos os drivers foram instalados");
        }

        private void RestaurarWifi()
        {
            if (PerguntarOrigem("*.xml", SearchOption.TopDirectoryOnly) is not string origem) return;
            foreach (var (rede, resultado) in _servicos.Backup.RestaurarWifi(origem))
                Tela.MostrarResultado(_servicos.Runner, resultado, $"{rede}: restaurada.", $"{rede}: falhou");
        }

        private static string? PerguntarDestino(IEnumerable<string>? origens = null, long bytes = 0)
        {
            string destino = Tela.Perguntar("Pasta de destino (ex.: E:\\Backup; vazio cancela)");
            if (destino.Length == 0) return null;
            var problema = BackupService.ValidarDestino(destino, origens ?? [], bytes);
            if (problema == null) return destino;
            AnsiConsole.MarkupLine($"[red]Destino inválido:[/] {Markup.Escape(problema)}");
            return null;
        }

        private static string? PerguntarOrigem(string filtro, SearchOption busca)
        {
            string origem = Tela.Perguntar("Pasta do backup (vazio cancela)");
            if (origem.Length == 0) return null;
            if (Directory.Exists(origem) && Directory.EnumerateFiles(origem, filtro, busca).Any()) return origem;
            AnsiConsole.MarkupLine($"[red]Nenhum arquivo {filtro} encontrado nessa pasta.[/]");
            return null;
        }
    }
}
