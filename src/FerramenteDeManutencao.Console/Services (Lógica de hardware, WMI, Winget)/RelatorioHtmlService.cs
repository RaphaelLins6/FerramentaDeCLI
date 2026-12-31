using System.Net;
using System.Text;
using ToolManutencao.Models;

namespace ToolManutencao.Services
{
    /// <summary>Gera um único arquivo HTML, sem dependências externas e pronto para imprimir.</summary>
    public class RelatorioHtmlService
    {
        private readonly string _pasta;

        public RelatorioHtmlService(string? pasta = null) =>
            _pasta = pasta ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Relatorios de TI");

        public string Salvar(RelatorioDiagnostico relatorio, DadosAtendimento atendimento)
        {
            Directory.CreateDirectory(_pasta);
            string caminho = Path.Combine(_pasta, $"Diagnostico_{relatorio.Computador}_{relatorio.Data:yyyy-MM-dd_HHmmss}.html");
            File.WriteAllText(caminho, Gerar(relatorio, atendimento), Encoding.UTF8);
            return caminho;
        }

        public static string Gerar(RelatorioDiagnostico r, DadosAtendimento a)
        {
            var html = new StringBuilder();
            html.Append($"""
                <!DOCTYPE html>
                <html lang="pt-BR">
                <head>
                <meta charset="utf-8">
                <meta name="viewport" content="width=device-width, initial-scale=1">
                <title>Diagnóstico de {E(r.Computador)}</title>
                <style>{Css}</style>
                </head>
                <body><main>
                <header><h1>Relatório de diagnóstico</h1><p>{E(r.Computador)}, {r.Data:dd/MM/yyyy} às {r.Data:HH:mm}</p></header>
                <dl class="dados">
                {Dado("Cliente", a.Cliente)}{Dado("Técnico", a.Tecnico)}{Dado("Modelo", r.Modelo)}{Dado("Número de série", r.NumeroSerie)}
                </dl>
                <p class="resumo {Classe(PiorNivel(r))}">{E(Resumo(r))}</p>

                """);

            var problemas = r.Itens.Where(i => i.Nivel is Nivel.Critico or Nivel.Atencao).OrderByDescending(i => i.Nivel).ToList();
            if (problemas.Count > 0)
            {
                html.Append("<section><h2>O que precisa de atenção</h2><ul class=\"acoes\">\n");
                foreach (var i in problemas)
                    html.Append($"<li>{Selo(i.Nivel)}<div><strong>{E(i.Nome)}:</strong> {E(i.Valor)}<br>{E(i.Recomendacao)}</div></li>\n");
                html.Append("</ul></section>\n");
            }

            if (!string.IsNullOrWhiteSpace(a.Servicos))
                html.Append($"<section><h2>Serviços realizados</h2><p>{E(a.Servicos)}</p></section>\n");

            html.Append("<section><h2>Todas as verificações</h2><table><thead><tr><th>Item</th><th>Resultado</th><th>Situação</th></tr></thead>\n");
            foreach (var grupo in r.Itens.GroupBy(i => i.Categoria))
            {
                html.Append($"<tbody><tr class=\"grupo\"><th colspan=\"3\">{E(grupo.Key)}</th></tr>\n");
                foreach (var i in grupo)
                {
                    // As recomendações dos problemas já aparecem no topo
                    bool repetida = i.Nivel is Nivel.Critico or Nivel.Atencao;
                    string nota = repetida || i.Recomendacao == null ? "" : $"<small>{E(i.Recomendacao)}</small>";
                    html.Append($"<tr><td>{E(i.Nome)}</td><td>{E(i.Valor)}{nota}</td><td>{Selo(i.Nivel)}</td></tr>\n");
                }
                html.Append("</tbody>\n");
            }
            html.Append("</table></section>\n<section><h2>Hardware</h2><table><tbody>\n");
            foreach (var (componente, detalhes) in r.Hardware)
                html.Append($"<tr><td>{E(componente)}</td><td>{E(detalhes)}</td></tr>\n");
            html.Append("</tbody></table></section>\n</main></body></html>\n");
            return html.ToString();
        }

        public static string Resumo(RelatorioDiagnostico r)
        {
            int criticos = r.Contar(Nivel.Critico), atencao = r.Contar(Nivel.Atencao), indisponiveis = r.Contar(Nivel.Indisponivel);
            string textoCriticos = criticos == 1 ? "1 problema crítico" : $"{criticos} problemas críticos";
            string textoAtencao = atencao == 1 ? "1 item precisa de atenção" : $"{atencao} itens precisam de atenção";
            string texto = (criticos, atencao) switch
            {
                (0, 0) => "Nenhum problema encontrado.",
                (0, _) => $"{textoAtencao}.",
                (_, 0) => $"{textoCriticos}.",
                _ => $"{textoCriticos} e {textoAtencao}."
            };
            string textoIndisponiveis = indisponiveis == 1 ? "1 item não pôde ser verificado." : $"{indisponiveis} itens não puderam ser verificados.";
            return indisponiveis > 0 ? $"{texto} {textoIndisponiveis}" : texto;
        }

        public static string Rotulo(Nivel nivel) => nivel switch
        {
            Nivel.Ok => "OK",
            Nivel.Atencao => "Atenção",
            Nivel.Critico => "Crítico",
            Nivel.Informativo => "Informativo",
            _ => "Não verificado"
        };

        private static Nivel PiorNivel(RelatorioDiagnostico r) => r.Itens.Select(i => i.Nivel).DefaultIfEmpty(Nivel.Indisponivel).Max();

        private static string Classe(Nivel nivel) => nivel.ToString().ToLowerInvariant();

        private static string Selo(Nivel nivel) => $"<span class=\"selo {Classe(nivel)}\">{Rotulo(nivel)}</span>";

        private static string Dado(string nome, string valor) =>
            string.IsNullOrWhiteSpace(valor) ? "" : $"<div><dt>{nome}</dt><dd>{E(valor)}</dd></div>";

        private static string E(string? texto) => WebUtility.HtmlEncode(texto ?? "");

        private const string Css = """

            *{box-sizing:border-box}
            body{margin:0;background:#eef1f4;color:#1c2733;font:15px/1.5 "Segoe UI",system-ui,sans-serif}
            main{max-width:860px;margin:24px auto;padding:36px 40px;background:#fff;border-radius:6px}
            h1{margin:0;font-size:27px;line-height:1.2}
            header p{margin:4px 0 0;color:#566573}
            h2{margin:32px 0 10px;font-size:18px}
            .dados{display:flex;flex-wrap:wrap;gap:12px 36px;margin:22px 0}
            dt{font-size:13px;color:#566573}
            dd{margin:0;font-weight:600}
            .resumo{margin:0;padding:14px 18px;border-radius:6px;font-size:17px;font-weight:600}
            .acoes{list-style:none;margin:0;padding:0}
            .acoes li{display:flex;gap:14px;align-items:flex-start;padding:10px 0;border-top:1px solid #dfe4e8}
            .acoes li:first-child{border-top:0}
            .acoes .selo{flex:0 0 108px;text-align:center}
            .acoes div{min-width:0;overflow-wrap:anywhere}
            table{width:100%;border-collapse:collapse}
            th,td{padding:7px 10px;text-align:left;vertical-align:top;border-bottom:1px solid #dfe4e8;overflow-wrap:anywhere}
            td:first-child{width:34%}
            td:nth-child(3){width:130px}
            thead th{font-size:13px;color:#566573}
            .grupo th{padding-top:16px;color:#1f4e79}
            small{display:block;color:#566573}
            .selo{display:inline-block;padding:1px 9px;border-radius:4px;font-size:13px;font-weight:600;white-space:nowrap}
            .ok{background:#dcf2e3;color:#14532d}
            .atencao{background:#fdecc2;color:#6b3f00}
            .critico{background:#fbd9d6;color:#8a1410}
            .informativo{background:#dde9f7;color:#1b4470}
            .indisponivel{background:#e4e7ea;color:#3d4853}
            @media(max-width:600px){main{margin:0;padding:22px 16px;border-radius:0}.acoes li{display:block}td:nth-child(3){width:auto}}
            @page{margin:14mm}
            @media print{body{background:#fff;font-size:12px;-webkit-print-color-adjust:exact;print-color-adjust:exact}main{max-width:none;margin:0;padding:0}tr,li{break-inside:avoid}h2{break-after:avoid}}

            """;
    }
}
