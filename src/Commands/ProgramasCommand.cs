using Spectre.Console;
using ToolManutencao.Models;
using ToolManutencao.Services;

namespace ToolManutencao.Commands
{
    public class ProgramasCommand
    {
        private readonly Servicos _servicos;

        public ProgramasCommand(Servicos servicos) => _servicos = servicos;

        public void ExibirMenu() => Tela.Menu(_servicos.Runner, "Programas", Color.Green, "Selecione a opção desejada:",
            ("Instalar por Perfil", InstalarPorPerfil),
            ("Escolher Programas", EscolherProgramas),
            ("Atualizar Todos os Programas", Atualizar));

        private void InstalarPorPerfil()
        {
            var catalogo = Carregar();
            if (catalogo == null) return;

            MostrarPerfis(catalogo);
            string nome = Tela.Escolher("Qual perfil deseja instalar?", [.. catalogo.Perfis.Select(p => p.Nome), Tela.Voltar]);
            var perfil = catalogo.Perfis.FirstOrDefault(p => p.Nome == nome);
            if (perfil != null) ConfirmarEInstalar(CatalogoService.ProgramasDoPerfil(catalogo, perfil));
        }

        private void EscolherProgramas()
        {
            var catalogo = Carregar();
            if (catalogo == null) return;

            var escolhidos = AnsiConsole.Prompt(new MultiSelectionPrompt<Programa>()
                .Title("Selecione os programas que deseja [green]instalar[/]")
                .NotRequired()
                .PageSize(20)
                .MoreChoicesText("[grey](use as setas para ver mais)[/]")
                .InstructionsText("[grey]([blue]<espaço>[/] seleciona, [green]<enter>[/] confirma; sem seleção, volta)[/]")
                .UseConverter(p => Markup.Escape(p.Nome))
                .AddChoices(catalogo.Programas));
            if (escolhidos.Count > 0) ConfirmarEInstalar(escolhidos);
        }

        private void ConfirmarEInstalar(IReadOnlyCollection<Programa> programas)
        {
            AnsiConsole.MarkupLine($"Serão instalados: [blue]{Markup.Escape(string.Join(", ", programas.Select(p => p.Nome)))}[/]");
            if (Tela.Confirmar("Continuar?", true)) Instalar(programas);
        }

        /// <returns>Quantidade de falhas.</returns>
        public int Instalar(IReadOnlyCollection<Programa> programas)
        {
            int falhas = 0;
            foreach (var programa in programas)
            {
                var (situacao, motivo) = Tela.Aguardar($"Instalando {programa.Nome}...", () => _servicos.Winget.Instalar(programa));
                string nome = Markup.Escape(programa.Nome);
                AnsiConsole.MarkupLine(situacao switch
                {
                    SituacaoInstalacao.Instalado => $"[green]OK[/]    {nome} instalado.",
                    SituacaoInstalacao.JaInstalado => $"[green]OK[/]    {nome} já estava instalado.",
                    _ => $"[red]ERRO[/]  Falha em {nome}: {Markup.Escape(motivo)}"
                });
                if (situacao == SituacaoInstalacao.Falhou) falhas++;
            }

            AnsiConsole.MarkupLine($"\n[green]{programas.Count - falhas} concluído(s)[/], [{(falhas > 0 ? "red" : "grey")}]{falhas} com falha[/].");
            if (falhas > 0) Tela.MostrarCaminhoLog(_servicos.Runner);
            return falhas;
        }

        private void Atualizar()
        {
            _servicos.Winget.ListarAtualizacoes();
            AnsiConsole.MarkupLine("\n[yellow]Salve seus trabalhos: a atualização pode fechar programas abertos.[/]");
            if (Tela.Confirmar("Atualizar tudo o que está na lista?")) AtualizarTudo();
        }

        public bool AtualizarTudo()
        {
            var resultado = _servicos.Winget.AtualizarTudo();
            Tela.MostrarResultado(_servicos.Runner, resultado, "Atualização concluída.", "Nem todos os programas foram atualizados");
            return resultado.Sucesso;
        }

        public Catalogo? Carregar()
        {
            try { return _servicos.Catalogo.Carregar(); }
            catch (InvalidDataException ex)
            {
                AnsiConsole.MarkupLine($"[red]{Markup.Escape(ex.Message)}[/]");
                return null;
            }
        }

        public static void MostrarPerfis(Catalogo catalogo)
        {
            var table = new Table().Border(TableBorder.Rounded).AddColumns("Perfil", "Para que serve", "Programas");
            foreach (var perfil in catalogo.Perfis)
                table.AddRow(Markup.Escape(perfil.Nome), Markup.Escape(perfil.Descricao ?? ""),
                    Markup.Escape(string.Join(", ", CatalogoService.ProgramasDoPerfil(catalogo, perfil).Select(p => p.Nome))));
            AnsiConsole.Write(table);
        }
    }
}
