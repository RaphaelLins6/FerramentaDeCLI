using Spectre.Console;
using ToolManutencao.Services;

namespace ToolManutencao.Commands
{
    public class ManutencaoCommand
    {
        private readonly Servicos _servicos;

        public ManutencaoCommand(Servicos servicos) => _servicos = servicos;

        public void ExibirMenu() => Tela.Menu(_servicos.Runner, "Sistema", Color.Cyan1, "Selecione a manutenção desejada:",
            ("Limpeza de Disco", Limpar),
            ("Reparo do Windows (DISM/SFC)", Reparar),
            ("Criar Ponto de Restauração", CriarPonto),
            ("Ativar Desempenho Máximo", AtivarDesempenho),
            ("Status da Licença do Windows", MostrarLicenca));

        private void Limpar()
        {
            if (MostrarPrevia() > 0 && Tela.Confirmar("Apagar esses arquivos?")) LimparTemporarios();

            const string naoAbrir = "Não abrir";
            var discos = DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady).Select(d => d.Name);
            string escolha = Tela.Escolher("\nAbrir também a Limpeza de Disco do Windows em qual disco?", [naoAbrir, .. discos]);
            if (escolha == naoAbrir) return;

            AnsiConsole.MarkupLine("[grey]Escolha o que limpar na janela do Windows e feche-a para continuar...[/]");
            Tela.MostrarResultado(_servicos.Runner, _servicos.Runner.ExecutarInterativo("cleanmgr.exe", "/d", escolha[..2]),
                "Limpeza de Disco do Windows encerrada.", "Não foi possível executar a Limpeza de Disco");
        }

        /// <returns>Quantidade de arquivos que podem ser apagados.</returns>
        public int MostrarPrevia()
        {
            var previa = Tela.Aguardar("Calculando o que pode ser limpo...", () =>
                LimpezaService.PastasTemporarias().Select(p => (Pasta: p, Dados: _servicos.Limpeza.Calcular(p))).ToList());

            var table = new Table().Border(TableBorder.Rounded).AddColumns("Pasta", "Arquivos", "Tamanho");
            foreach (var (pasta, dados) in previa)
                table.AddRow(Markup.Escape(pasta), dados.Arquivos.ToString("N0"), FormatarMb(dados.Bytes));
            AnsiConsole.Write(table);
            AnsiConsole.MarkupLine("[grey]Arquivos das últimas 24 horas são preservados.[/]");

            int total = previa.Sum(p => p.Dados.Arquivos);
            if (total == 0) AnsiConsole.MarkupLine("[green]Não há temporários antigos para limpar.[/]");
            return total;
        }

        public void LimparTemporarios()
        {
            var pastas = LimpezaService.PastasTemporarias();
            var resultados = Tela.Aguardar("Limpando temporários...", () => pastas.Select(_servicos.Limpeza.Limpar).ToList());
            string resumo = $"{resultados.Sum(r => r.Arquivos):N0} arquivo(s) apagado(s), {FormatarMb(resultados.Sum(r => r.Bytes))} liberados, {resultados.Sum(r => r.Ignorados):N0} em uso ou sem permissão";
            _servicos.Runner.Registrar($"LIMPEZA {string.Join("; ", pastas)}: {resumo}");
            AnsiConsole.MarkupLine($"[green]Limpeza concluída:[/] {resumo}.");
        }

        public void LimparAptComPausa()
        {
            if (Tela.Confirmar("Limpar o cache de pacotes do APT?"))
                Tela.MostrarResultado(_servicos.Runner, _servicos.Runner.ExecutarInterativo("sudo", "apt-get", "clean"), "Limpeza concluída!", "A limpeza falhou");
            Tela.Pausar();
        }

        private void Reparar()
        {
            AnsiConsole.MarkupLine("[grey]Pode levar mais de 30 minutos. Não feche a janela.[/]\n");
            if (!Tela.OferecerPonto(_servicos.Pontos, "reparo do Windows")) return;

            // O DISM vem primeiro: ele repara a imagem que o SFC usa como fonte
            var dism = Tela.Aguardar("DISM RestoreHealth...", _servicos.Manutencao.ExecutarDism);
            Tela.MostrarResultado(_servicos.Runner, dism,
                dism.CodigoSaida == ManutencaoService.ReinicioNecessario ? "DISM concluído. Reinicie o computador para finalizar." : "DISM concluído.",
                "O DISM falhou");

            var sfc = Tela.Aguardar("SFC Scannow...", _servicos.Manutencao.ExecutarSfc);
            Tela.MostrarResultado(_servicos.Runner, sfc, "SFC concluído.", "O SFC encontrou problemas ou não terminou");

            // As últimas linhas do SFC dizem se havia arquivos corrompidos e se foram reparados
            var linhas = sfc.Saida.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            foreach (var linha in linhas.TakeLast(3)) AnsiConsole.MarkupLine($"[grey]{Markup.Escape(linha)}[/]");
        }

        private void CriarPonto() =>
            Tela.MostrarPonto(Tela.Aguardar("Criando ponto de restauração...", () => _servicos.Pontos.Criar("Ferramenta de TI: ponto manual")));

        private void AtivarDesempenho() =>
            Tela.MostrarResultado(_servicos.Runner, _servicos.Manutencao.AtivarDesempenhoMaximo(), "Desempenho Máximo ativado!", "Não foi possível ativar o plano");

        private void MostrarLicenca()
        {
            var resultado = Tela.Aguardar("Consultando a licença...", _servicos.Manutencao.ConsultarLicenca);
            Tela.MostrarResultado(_servicos.Runner, resultado, resultado.Saida, "Não foi possível consultar a licença");
        }

        private static string FormatarMb(long bytes) => $"{bytes / (1024.0 * 1024.0):N1} MB";
    }
}
