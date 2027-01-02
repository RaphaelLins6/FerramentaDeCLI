using Spectre.Console;
using ToolManutencao.Services;

namespace ToolManutencao.Commands
{
    public class RedeCommand
    {
        private readonly Servicos _servicos;
        private readonly bool _windows = OperatingSystem.IsWindows();

        public RedeCommand(Servicos servicos) => _servicos = servicos;

        public void ExibirMenu()
        {
            string quantidade = _windows ? "-n" : "-c";
            List<(string, Action)> opcoes =
            [
                ("Teste de Latência (Ping 8.8.8.8)", () => Executar("ping", "8.8.8.8", quantidade, "10")),
                ("Rastrear Rota (Tracert/Traceroute)", () => Executar(_windows ? "tracert" : "traceroute", "8.8.8.8")),
                ("Teste do Roteador (Gateway)", () => TestarGateway(quantidade)),
                ("Testar Porta de um Servidor", TestarPorta),
                ("Verificar DNS (NSLookup)", () => Executar("nslookup", "google.com")),
                ("Ver Cache DNS (Endereços Consultados)", MostrarCacheDns),
                ("Limpar Cache DNS (Flush DNS)", LimparDns),
                ("Informações de Interface (IPConfig/IP A)", () => Executar(_windows ? "ipconfig" : "ip", _windows ? "/all" : "a"))
            ];
            if (_windows)
            {
                opcoes.Add(("Renovar Endereço IP (DHCP)", RenovarIp));
                opcoes.Add(("Redefinir a Rede (Winsock e TCP/IP)", Redefinir));
            }
            Tela.Menu(_servicos.Runner, "Rede", Color.Blue, "Selecione o teste ou ação de rede:", [.. opcoes]);
        }

        private void Executar(string arquivo, params string[] argumentos)
        {
            AnsiConsole.MarkupLine($"[yellow]Executando:[/] {Markup.Escape($"{arquivo} {string.Join(' ', argumentos)}")}\n");
            var resultado = _servicos.Runner.ExecutarInterativo(arquivo, argumentos);
            if (!resultado.Sucesso)
                AnsiConsole.MarkupLine($"\n[yellow]O comando terminou com problema: {Markup.Escape(resultado.Motivo)}[/]");
        }

        private void TestarGateway(string quantidade)
        {
            var gateway = RedeService.ObterGateway();
            if (gateway == null)
            {
                AnsiConsole.MarkupLine("[red]Nenhum roteador configurado.[/] Verifique o cabo, o Wi-Fi e o DHCP.");
                return;
            }
            Executar("ping", gateway.ToString(), quantidade, "5");
            AnsiConsole.MarkupLine("[grey]Alguns roteadores não respondem a ping mesmo funcionando.[/]");
        }

        private void TestarPorta()
        {
            string host = Tela.Perguntar("Endereço do servidor (ex.: 192.168.0.10)");
            if (host.Length == 0) return;
            int porta = AnsiConsole.Prompt(new TextPrompt<int>("Porta (ex.: 3389, 445, 9100):")
                .ValidationErrorMessage("[red]Digite um número.[/]")
                .Validate(p => p is > 0 and <= 65535 ? ValidationResult.Success() : ValidationResult.Error("[red]A porta vai de 1 a 65535.[/]")));

            var falha = Tela.Aguardar("Testando...", () => _servicos.Rede.TestarPorta(host, porta));
            AnsiConsole.MarkupLine(falha == null
                ? $"[green]A porta {porta} de {Markup.Escape(host)} está aberta.[/]"
                : $"[red]Não foi possível conectar:[/] {Markup.Escape(falha)}");
        }

        public void MostrarCacheDns()
        {
            if (!OperatingSystem.IsWindows())
            {
                Executar("sudo", "resolvectl", "show-cache");
                return;
            }

            var enderecos = Tela.Aguardar("Lendo o cache DNS...", _servicos.Rede.LerCacheDns);
            if (enderecos.Count == 0)
                AnsiConsole.MarkupLine("[yellow]O cache DNS está vazio.[/]");
            else
            {
                var table = new Table().Border(TableBorder.Rounded).AddColumns("Endereço", "Expira em");
                foreach (var (endereco, expira) in enderecos)
                    table.AddRow(Markup.Escape(endereco), $"{(int)expira.TotalHours:00}:{expira:mm\\:ss}");
                AnsiConsole.Write(table);
                AnsiConsole.MarkupLine($"[bold]{enderecos.Count} endereço(s) no cache.[/]");
            }
            AnsiConsole.MarkupLine("[grey]Inclui a aba anônima e também o que os programas consultam sozinhos. Cada endereço some quando expira.[/]");
            AnsiConsole.MarkupLine("[grey]Se o DNS seguro do navegador estiver ligado, os sites abertos nele não aparecem aqui.[/]");
        }

        private void LimparDns()
        {
            var resultado = _windows
                ? _servicos.Runner.Executar("ipconfig.exe", ["/flushdns"])
                : _servicos.Runner.ExecutarInterativo("sudo", "resolvectl", "flush-caches");
            Tela.MostrarResultado(_servicos.Runner, resultado, "Cache DNS limpo com sucesso!", "Não foi possível limpar o cache DNS");
        }

        private void RenovarIp()
        {
            AnsiConsole.MarkupLine("[yellow]A conexão cai por alguns segundos. Não use durante um acesso remoto.[/]");
            if (!Tela.Confirmar("Continuar?")) return;
            Tela.MostrarResultado(_servicos.Runner, Tela.Aguardar("Renovando o endereço...", _servicos.Rede.RenovarIp),
                "Endereço IP renovado.", "Não foi possível renovar em todos os adaptadores");
        }

        private void Redefinir()
        {
            AnsiConsole.MarkupLine("[yellow]Volta a rede às configurações de fábrica do Windows. IP e DNS fixos são perdidos, VPNs podem precisar ser refeitas e é preciso reiniciar.[/]");
            AnsiConsole.MarkupLine("[grey]A configuração atual fica gravada no log.[/]\n");
            if (!Tela.Confirmar("Redefinir a rede?") || !Tela.OferecerPonto(_servicos.Pontos, "redefinir rede")) return;

            foreach (var (etapa, resultado) in Tela.Aguardar("Redefinindo a rede...", _servicos.Rede.Redefinir))
                Tela.MostrarResultado(_servicos.Runner, resultado, $"{etapa}: redefinido.", $"{etapa}: terminou com problema");
            AnsiConsole.MarkupLine("\n[yellow]Reinicie o computador para concluir.[/]");
        }
    }
}
