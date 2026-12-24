namespace BatteryTray.Core;

/// <summary>Grupos da tela "O que mudou" (2026-11-17, escolhidos pelo Dillan), nesta ordem. Novidades (Features) entrou na 0.2.5, pedida por ele para o Natal e a aparencia.</summary>
public enum ChangeGroup { Features, Devices, Confirmed, Languages, Fixes }

/// <summary>Uma novidade da tela "O que mudou" (2026-11-12). Glyph = traco 20x20, como os desenhos das telas.</summary>
/// Credit = agradecimento a quem fez (2026-11-16): "@login" do PR; nas linguas, na lingua de quem traduziu, igual em qualquer idioma do app.
/// Text: em Aparelhos e Confirmados, o tipo (Mouse, Fone) embaixo do nome; em Idiomas nao aparece; em Ajustes, a frase.
/// Important = aparece tambem para quem ja estava nesta versao, por mais uma atualizacao (2026-11-17).
public sealed record Change(string Version, ChangeGroup Group, string Glyph, string TitlePt, string TitleEn, string TextPt, string TextEn,
    string CreditPt = "", string CreditEn = "", bool Important = false)
{
    public string Credit => L.T(CreditPt, CreditEn);
    public string Title => L.T(TitlePt, TitleEn);
    public string Text => L.T(TextPt, TextEn);
}

/// <summary>
/// Tela depois de cada atualizacao (mostra aprovada em 2026-11-12:
/// https://claude.ai/artifact/EpnC2HpjG4dvKsRHs8uBuS): resumo e apoio, depois
/// "O que mudou". Novidade nova entra no topo de All, com a versao do main.
/// </summary>
public static class Changes
{
    // Versao que abre com a tela do aviso do Windows Defender (2026-12-01, aprovada pelo Dillan; antes era uma frase no topo da tela de apoio).
    // Recados antigos (a chave em ingles fica nas tabelas das linguas): 0.2.1 "Obrigado to everyone who came from Instagram...";
    // 0.2.2 "Obrigado to everyone opening PRs to help. Your submissions already add up to over 100 captures...".
    public const string DefenderNoticeVersion = "0.2.4";

    /// <summary>A tela do aviso aparece uma vez, para quem vem de antes dela (2026-12-08, decisao do Dillan: na 0.2.5 so quem ainda nao viu).</summary>
    public static bool ShowsDefenderNotice(string last) =>
        (Version.TryParse(last, out var v) ? v : new Version(0, 0)) < Version.Parse(DefenderNoticeVersion);

    // Versao que traz o tema de Natal (2026-12-08): a tela de escolha aparece uma vez, para quem vem de antes dela, e so em dezembro.
    public const string SeasonChoiceVersion = "0.2.5";

    public static bool ShowsSeasonChoice(string last, DateTime today) =>
        Look.SeasonOffered(today) && (Version.TryParse(last, out var v) ? v : new Version(0, 0)) < Version.Parse(SeasonChoiceVersion);

    public static readonly Change[] All =
    {
        // 0.2.7 (2026-12-22): hotfix do menu da bandeja; as novidades da 0.2.6 seguem aqui para quem vem direto da 0.2.5.
        // 0.2.6 (2026-12-18): nomes, juntar dongle e Bluetooth e controles iguais (pagina aprovada pelo Dillan); Omni (#332, #74, @ashvintam),
        // Keris (#166, @kutsaltotem), Cyclone 2 confirmado (#175, @StateDusk), espanhol (PR #335). A base no .NET 10 nao muda nada para quem usa.
        new("0.2.7", ChangeGroup.Features, "M4 16l.8-3.4L13 4.4l2.6 2.6-8.2 8.2zM11.4 6l2.6 2.6",
            "Nomes dos aparelhos", "Device names",
            "Abra a lista de outros aparelhos no painel e clique em Editar nomes.", "Open the list of other devices in the panel and click Edit names."),
        new("0.2.7", ChangeGroup.Features, "M8 12l4-4M9 6l1.5-1.5a3.5 3.5 0 0 1 5 5L14 11M11 14l-1.5 1.5a3.5 3.5 0 0 1-5-5L6 9",
            "Dongle e Bluetooth juntos", "Dongle and Bluetooth together",
            "O mesmo aparelho nas duas conexões pode virar uma linha só.", "The same device on both connections can become a single row."),
        new("0.2.7", ChangeGroup.Features, "M6.5 5h7a5 5 0 0 1 0 10h-7a5 5 0 0 1 0-10zM6.5 8.5v3M5 10h3",
            "Controles iguais", "Identical controllers",
            "Dois DualSense, DualShock 4 ou Switch Pro aparecem cada um na sua linha.", "Two DualSense, DualShock 4 or Switch Pro controllers each get their own row."),
        // 2026-12-21 (pedido do Dillan): menu da bandeja e app mais leve (451e831), HyperX Cloud II 018B (envio por e-mail, sem nome) e G535 (#236).
        new("0.2.7", ChangeGroup.Features, "M4 6h12M4 10h12M4 14h12",
            "Menu da bandeja no tema", "Tray menu in Joule’s theme",
            "O menu do botão direito segue o tema claro ou escuro.", "The right-click menu follows the light or dark theme."),
        new("0.2.7", ChangeGroup.Features, "M10 4v10M6 10l4 4 4-4M4 16h12",
            "App mais leve", "Lighter app",
            "Download menor e menos espaço no disco.", "Smaller download and less disk space."),
        new("0.2.7", ChangeGroup.Devices, "M4 12v-2a6 6 0 0 1 12 0v2M4 12h2.5v4H4zM13.5 12H16v4h-2.5z",
            "SteelSeries Arctis Nova Pro Omni", "SteelSeries Arctis Nova Pro Omni",
            "Fone", "Headset", "Obrigado, @ashvintam", "Thanks, @ashvintam"),
        new("0.2.7", ChangeGroup.Devices, "M10 2.5a4.5 4.5 0 0 1 4.5 4.5v6a4.5 4.5 0 0 1-9 0V7A4.5 4.5 0 0 1 10 2.5zM10 5.5v3",
            "ROG Keris Wireless AimPoint", "ROG Keris Wireless AimPoint",
            "Mouse, receptor Omni", "Mouse, Omni receiver", "Obrigado, @kutsaltotem", "Thanks, @kutsaltotem"),
        new("0.2.7", ChangeGroup.Confirmed, "M4.5 10.5l3.5 3.5 7.5-8",
            "GameSir Cyclone 2", "GameSir Cyclone 2",
            "Controle", "Controller", "Obrigado, @StateDusk", "Thanks, @StateDusk"),
        new("0.2.7", ChangeGroup.Languages, "M10 3a7 7 0 1 0 7 7M10 3c2 2 3 4.5 3 7s-1 5-3 7c-2-2-3-4.5-3-7s1-5 3-7zM3 10h14",
            "Español, actualizado", "Español, actualizado",
            "Para trocar, vá em Configurações.", "To change it, go to Settings.", "¡Gracias, @max20211410!", "¡Gracias, @max20211410!"),
        new("0.2.7", ChangeGroup.Fixes, "M4 12v-2a6 6 0 0 1 12 0v2M4 12h2.5v4H4zM13.5 12H16v4h-2.5z",
            "HyperX Cloud II Wireless", "HyperX Cloud II Wireless",
            "O fone agora mostra a bateria.", "The headset now shows its battery."),
        new("0.2.7", ChangeGroup.Fixes, "M4 12v-2a6 6 0 0 1 12 0v2M4 12h2.5v4H4zM13.5 12H16v4h-2.5z",
            "Logitech G535", "Logitech G535",
            "O fone agora mostra a bateria.", "The headset now shows its battery.", "Obrigado, @CHIKAFUSAA", "Thanks, @CHIKAFUSAA"),
        // 0.2.5 (2026-12-08, texto revisto pelo Dillan no chat): Natal, cor de destaque, tema claro/escuro e animacoes como Novidades; GravaStar (PR #312),
        // Cyclone 2 (capturas da #175, @StateDusk), Keychron G5 confirmado, espanhol atualizado (PR #316), Aerox sem nivel (#106, @rickvdsommen).
        new("0.2.5", ChangeGroup.Features, "M10 3l2 4.2 4.6.6-3.3 3.2.8 4.6L10 13.4l-4.1 2.2.8-4.6-3.3-3.2 4.6-.6z",
            "Tema de Natal", "Christmas theme",
            "Disponível até 31 de dezembro. Liga e desliga em Configurações.", "Available until December 31. Turn it on or off in Settings."),
        new("0.2.5", ChangeGroup.Features, "M10 3c3 4 5 6.5 5 9a5 5 0 0 1-10 0c0-2.5 2-5 5-9z",
            "Cor de destaque", "Accent color",
            "O amarelo do Joule ou uma de 8 cores, em Configurações.", "Joule yellow or one of 8 colors, in Settings."),
        new("0.2.5", ChangeGroup.Features, "M10 3a7 7 0 1 0 0 14a7 7 0 1 0 0-14M10 3v14",
            "Tema claro e escuro", "Light and dark theme",
            "Agora configurável, sem depender do Windows.", "Now a setting of its own, apart from Windows.",
            "Obrigado, @kaan_afk_", "Thanks, @kaan_afk_"), // Instagram de quem pediu (Dillan, 2026-12-08)
        new("0.2.5", ChangeGroup.Features, "M4 6h5M4 10h8M4 14h5M13 6l4 4-4 4",
            "Animações atualizadas", "Updated animations",
            "O painel abre mais rápido e a barra anda até o valor novo.", "The panel opens faster and the bar slides to the new value."),
        new("0.2.5", ChangeGroup.Devices, "M3 6h14v8H3zM6 9h1M9.5 9h1M13 9h1M7 11.5h6",
            "GravaStar Mercury K98 Pro", "GravaStar Mercury K98 Pro",
            "Teclado, receptor 8K", "Keyboard, 8K receiver", "Obrigado, @givlsy-cleon", "Thanks, @givlsy-cleon"),
        new("0.2.5", ChangeGroup.Devices, "M6.5 5h7a5 5 0 0 1 0 10h-7a5 5 0 0 1 0-10zM6.5 8.5v3M5 10h3",
            "GameSir Cyclone 2", "GameSir Cyclone 2",
            "Controle", "Controller", "Obrigado, @StateDusk", "Thanks, @StateDusk"),
        new("0.2.5", ChangeGroup.Confirmed, "M4.5 10.5l3.5 3.5 7.5-8",
            "Keychron G5", "Keychron G5",
            "Mouse, receptor Ultra-Link 8K", "Mouse, Ultra-Link 8K receiver"),
        new("0.2.5", ChangeGroup.Languages, "M10 3a7 7 0 1 0 7 7M10 3c2 2 3 4.5 3 7s-1 5-3 7c-2-2-3-4.5-3-7s1-5 3-7zM3 10h14",
            "Español, actualizado", "Español, actualizado",
            "Para trocar, vá em Configurações.", "To change it, go to Settings.", "¡Gracias, @max20211410!", "¡Gracias, @max20211410!"),
        new("0.2.5", ChangeGroup.Fixes, "M10 3a7 7 0 1 0 0 14a7 7 0 1 0 0-14M6.5 10h7",
            "Aerox sem nível", "Aerox without a level",
            "O painel diz quando o mouse não informa o nível.", "The panel says when the mouse doesn’t report its level.", "Obrigado, @rickvdsommen", "Thanks, @rickvdsommen"),
        // 2026-12-14: PR #329 (@mal0andre, autor da #12) e o relato da #326 (@Mahdi-Askari).
        new("0.2.5", ChangeGroup.Fixes, "M4 12v-2a6 6 0 0 1 12 0v2M4 12h2.5v4H4zM13.5 12H16v4h-2.5z",
            "HyperX Cloud Alpha Wireless", "HyperX Cloud Alpha Wireless",
            "O fone agora mostra a bateria.", "The headset now shows its battery.", "Obrigado, @mal0andre", "Thanks, @mal0andre"),
        new("0.2.5", ChangeGroup.Fixes, "M4 12v-2a6 6 0 0 1 12 0v2M4 12h2.5v4H4zM13.5 12H16v4h-2.5z",
            "Arctis 7 desligado", "Arctis 7 turned off",
            "Aparece como desligado, sem 0% e sem aviso de bateria fraca.", "Shows as off, with no 0% and no low-battery warning.", "Obrigado, @Mahdi-Askari", "Thanks, @Mahdi-Askari"),
        // 0.2.4 (2026-11-24, texto aprovado pelo Dillan): auditoria de 21/11, ROG Pelta, espanhol, M900, DualShock 4; 01/12: Switch Pro e turco (testados e aprovados pelo Dillan no Teste 0.1.52).
        new("0.2.4", ChangeGroup.Devices, "M4 12v-2a6 6 0 0 1 12 0v2M4 12h2.5v4H4zM13.5 12H16v4h-2.5z",
            "ASUS ROG Pelta", "ASUS ROG Pelta",
            "Fone", "Headset", "Obrigado, @Mex676767", "Thanks, @Mex676767"),
        new("0.2.4", ChangeGroup.Devices, "M10 2.5a4.5 4.5 0 0 1 4.5 4.5v6a4.5 4.5 0 0 1-9 0V7A4.5 4.5 0 0 1 10 2.5zM10 5.5v3",
            "M900 Pro 8K", "M900 Pro 8K",
            "Mouse, receptor 8K", "Mouse, 8K receiver"),
        new("0.2.4", ChangeGroup.Devices, "M6.5 5h7a5 5 0 0 1 0 10h-7a5 5 0 0 1 0-10zM6.5 8.5v3M5 10h3",
            "Switch Pro Controller", "Switch Pro Controller",
            "Controle", "Controller", "Obrigado, @givlsy-cleon", "Thanks, @givlsy-cleon"),
        new("0.2.4", ChangeGroup.Languages, "M10 3a7 7 0 1 0 7 7M10 3c2 2 3 4.5 3 7s-1 5-3 7c-2-2-3-4.5-3-7s1-5 3-7zM3 10h14",
            "Español, nuevo", "Español, nuevo",
            "Para trocar, vá em Configurações.", "To change it, go to Settings.", "¡Gracias, @max20211410!", "¡Gracias, @max20211410!"),
        new("0.2.4", ChangeGroup.Languages, "M10 3a7 7 0 1 0 7 7M10 3c2 2 3 4.5 3 7s-1 5-3 7c-2-2-3-4.5-3-7s1-5 3-7zM3 10h14",
            "Türkçe, yeni", "Türkçe, yeni",
            "Para trocar, vá em Configurações.", "To change it, go to Settings.", "Teşekkürler, @kutsaltotem!", "Teşekkürler, @kutsaltotem!"),
        new("0.2.4", ChangeGroup.Fixes, "M10 4v10M6 10l4 4 4-4M4 16h12",
            "Atualização com o seu clique", "Updates on your click",
            "Só entra quando você clica em Reiniciar e atualizar.", "It only goes in when you click Restart and update."),
        new("0.2.4", ChangeGroup.Fixes, "M10 3a7 7 0 1 0 0 14a7 7 0 1 0 0-14M6.5 10h7",
            "Sem dado em vez de 0%", "No data instead of 0%",
            "Valor estranho aparece como \"sem dado\".", "An odd value shows as \"no data\"."),
        new("0.2.4", ChangeGroup.Fixes, "M6.5 5h7a5 5 0 0 1 0 10h-7a5 5 0 0 1 0-10zM6.5 8.5v3M5 10h3",
            "DualShock 4 cheio", "DualShock 4 when full",
            "Cheio agora mostra 100%.", "Full now shows 100%."),
        // 0.2.3 (preparada em 2026-11-18, nada lancado): PlayStation so lendo (item 32) e confirmados dos envios de 17 e 18/11.
        new("0.2.3", ChangeGroup.Devices, "M6.5 5h7a5 5 0 0 1 0 10h-7a5 5 0 0 1 0-10zM6.5 8.5v3M5 10h3",
            "DualSense no Bluetooth", "DualSense on Bluetooth",
            "Controle", "Controller"),
        new("0.2.3", ChangeGroup.Devices, "M6.5 5h7a5 5 0 0 1 0 10h-7a5 5 0 0 1 0-10zM6.5 8.5v3M5 10h3",
            "DualShock 4", "DualShock 4",
            "Controle", "Controller"),
        new("0.2.3", ChangeGroup.Confirmed, "M4.5 10.5l3.5 3.5 7.5-8",
            "HyperX Cloud Alpha 2 Wireless", "HyperX Cloud Alpha 2 Wireless",
            "Fone", "Headset"),
        new("0.2.3", ChangeGroup.Confirmed, "M4.5 10.5l3.5 3.5 7.5-8",
            "AULA F75 no receptor", "AULA F75 on the receiver",
            "Teclado", "Keyboard"),
        new("0.2.3", ChangeGroup.Confirmed, "M4.5 10.5l3.5 3.5 7.5-8",
            "Pulsar TenZ Signature Edition", "Pulsar TenZ Signature Edition",
            "Mouse, receptor Pulsar 8K", "Mouse, Pulsar 8K receiver"),
        new("0.2.3", ChangeGroup.Confirmed, "M4.5 10.5l3.5 3.5 7.5-8",
            "SteelSeries Arctis Nova 3P / 3X", "SteelSeries Arctis Nova 3P / 3X",
            "Fone", "Headset"),
        new("0.2.3", ChangeGroup.Confirmed, "M4.5 10.5l3.5 3.5 7.5-8",
            "Logitech G733", "Logitech G733",
            "Fone", "Headset"),
        new("0.2.3", ChangeGroup.Fixes, "M6 3h6l3 3v11H6zM12 3v3h3",
            "Envio mais claro", "Clearer submissions",
            "Marca sem permissão: o arquivo diz que nada foi perguntado.", "Brand not allowed: the file says nothing was asked."),
        new("0.2.2", ChangeGroup.Devices, "M10 2.5a4.5 4.5 0 0 1 4.5 4.5v6a4.5 4.5 0 0 1-9 0V7A4.5 4.5 0 0 1 10 2.5zM10 5.5v3",
            "ATK 1K DONGLE-PAW", "ATK 1K DONGLE-PAW",
            "Mouse", "Mouse", "Obrigado, @DiogoLss", "Thanks, @DiogoLss"),
        new("0.2.2", ChangeGroup.Devices, "M4 12v-2a6 6 0 0 1 12 0v2M4 12h2.5v4H4zM13.5 12H16v4h-2.5z",
            "ATK Mercury I / M1", "ATK Mercury I / M1",
            "Fone", "Headset", "Obrigado, @DiogoLss", "Thanks, @DiogoLss"),
        new("0.2.2", ChangeGroup.Devices, "M10 2.5a4.5 4.5 0 0 1 4.5 4.5v6a4.5 4.5 0 0 1-9 0V7A4.5 4.5 0 0 1 10 2.5zM10 5.5v3",
            "ATK A9 Ultra V2", "ATK A9 Ultra V2",
            "Mouse", "Mouse", "Obrigado, @BatuhanUyurca", "Thanks, @BatuhanUyurca"),
        new("0.2.2", ChangeGroup.Devices, "M10 2.5a4.5 4.5 0 0 1 4.5 4.5v6a4.5 4.5 0 0 1-9 0V7A4.5 4.5 0 0 1 10 2.5zM10 5.5v3",
            "Attack Shark V6", "Attack Shark V6",
            "Mouse", "Mouse", "Obrigado, @Ali-Fani", "Thanks, @Ali-Fani"),
        new("0.2.2", ChangeGroup.Confirmed, "M4.5 10.5l3.5 3.5 7.5-8",
            "AULA AU75", "AULA AU75",
            "Teclado", "Keyboard"),
        new("0.2.2", ChangeGroup.Confirmed, "M4.5 10.5l3.5 3.5 7.5-8",
            "Razer Basilisk V3 Pro 35K", "Razer Basilisk V3 Pro 35K",
            "Mouse", "Mouse"),
        new("0.2.2", ChangeGroup.Confirmed, "M4.5 10.5l3.5 3.5 7.5-8",
            "SteelSeries Arctis Nova 7 Gen 2", "SteelSeries Arctis Nova 7 Gen 2",
            "Fone", "Headset"),
        new("0.2.2", ChangeGroup.Confirmed, "M4.5 10.5l3.5 3.5 7.5-8",
            "Lamzu Maya X", "Lamzu Maya X",
            "Mouse", "Mouse"),
        new("0.2.2", ChangeGroup.Confirmed, "M4.5 10.5l3.5 3.5 7.5-8",
            "Dark Project Novus", "Dark Project Novus",
            "Mouse, receptor VGN/VXE", "Mouse, VGN/VXE receiver"),
        new("0.2.2", ChangeGroup.Languages, "M10 3a7 7 0 1 0 7 7M10 3c2 2 3 4.5 3 7s-1 5-3 7c-2-2-3-4.5-3-7s1-5 3-7zM3 10h14",
            "繁體中文, novo", "繁體中文, new",
            "Para trocar, vá em Configurações.", "To change it, go to Settings.", "謝謝，@mochi0820！", "謝謝，@mochi0820！"),
        new("0.2.2", ChangeGroup.Languages, "M10 3a7 7 0 1 0 7 7M10 3c2 2 3 4.5 3 7s-1 5-3 7c-2-2-3-4.5-3-7s1-5 3-7zM3 10h14",
            "Français, revu", "Français, revu",
            "Para trocar, vá em Configurações.", "To change it, go to Settings.", "Merci, @TukaLeHibou !", "Merci, @TukaLeHibou !"),
        new("0.2.2", ChangeGroup.Fixes, "M10 3a7 7 0 1 0 0 14a7 7 0 1 0 0-14M10 6.5V10l2.5 1.5",
            "Hora no seu formato", "Time in your format",
            "Segue o formato do Windows, 12 h ou 24 h.", "Follows your Windows format, 12-hour or 24-hour.", "Obrigado, Yim", "Thanks, Yim"),
        new("0.2.2", ChangeGroup.Fixes, "M4 5h12v11H4zM4 8.5h12M7.5 3v4M12.5 3v4",
            "Data certa no envio", "The right date on submissions",
            "O arquivo sai com a data comum em qualquer calendário.", "The file uses the standard date on any calendar."),
        new("0.2.1", ChangeGroup.Languages, "M10 3a7 7 0 1 0 7 7M10 3c2 2 3 4.5 3 7s-1 5-3 7c-2-2-3-4.5-3-7s1-5 3-7zM3 10h14",
            "En français", "En français",
            "Para trocar, vá em Configurações.", "To change it, go to Settings.", "Merci, @TukaLeHibou !", "Merci, @TukaLeHibou !"),
        new("0.2.1", ChangeGroup.Languages, "M10 3a7 7 0 1 0 7 7M10 3c2 2 3 4.5 3 7s-1 5-3 7c-2-2-3-4.5-3-7s1-5 3-7zM3 10h14",
            "На русском", "На русском",
            "Para trocar, vá em Configurações.", "To change it, go to Settings.", "Спасибо, @wrldwideme!", "Спасибо, @wrldwideme!"),
        new("0.2.1", ChangeGroup.Devices, "M4 12v-2a6 6 0 0 1 12 0v2M4 12h2.5v4H4zM13.5 12H16v4h-2.5z",
            "Razer BlackShark V3", "Razer BlackShark V3",
            "A bateria do fone pelo dongle, conferida no aparelho de quem fez.", "The headset battery through the dongle, checked on the contributor’s own headset.", "Obrigado, @Ali-Fani", "Thanks, @Ali-Fani"),
        new("0.2.1", ChangeGroup.Devices, "M7 3h6a3 3 0 0 1 3 3v8a3 3 0 0 1-3 3H7a3 3 0 0 1-3-3V6a3 3 0 0 1 3-3zM10 3v5",
            "AULA F75 e receptores AJAZZ 8K e Zaopin", "AULA F75 and the AJAZZ 8K and Zaopin receivers",
            "Mais aparelhos lidos, com o código vindo da comunidade.", "More devices read, with code from the community.", "Obrigado, @wrldwideme", "Thanks, @wrldwideme"),
        new("0.2.1", ChangeGroup.Fixes, "M3 7.5h12.5v5H3zM15.5 9h1.5v2h-1.5M5.5 10l2 1.5 3.5-3",
            "Verde quando completa", "Green when full",
            "Aparelho que informa a carga fica verde no widget e na bandeja ao chegar a 100%.", "Devices that report charging turn green on the widget and the tray when they reach 100%.", "Obrigado, Daniel Palma", "Thanks, Daniel Palma"),
        new("0.2.1", ChangeGroup.Fixes, "M16 10a6 6 0 1 1-1.8-4.3M16 3v3.5h-3.5",
            "Número em dia", "Up-to-date numbers",
            "Abrir o painel lê de novo quando a última leitura passou de uma hora.", "Opening the panel reads again when the last reading is over an hour old."),
        new("0.2.1", ChangeGroup.Fixes, "M10 14V4M6 8l4-4 4 4M4 16h12",
            "Enviar um aparelho, refeito", "Submit a device, reworked",
            "Telas novas, com Voltar em cada passo. Você marca qual é o seu aparelho e a bateria que ele mostra, e o relato sai na língua do app, com menos dados pessoais e os pedidos parecidos para apoiar.", "New screens, with Back on every step. You mark which device is yours and the battery it shows, and the report follows the app language, carries less personal data and shows similar requests to support."),
    };

    /// <summary>
    /// So as novidades da versao mais nova, se ela for mais nova que a de antes, mais as importantes da versao de antes.
    /// Desde 2026-11-24 (pedido do Dillan): a lista juntava varias versoes, e o Joule Teste, que conta 0.1.x, via todas.
    /// </summary>
    public static IReadOnlyList<Change> Since(string last)
    {
        var newest = All.Max(c => Version.Parse(c.Version))!;
        var from = Version.TryParse(last, out var v) ? v : new Version(0, 0);
        return All.Where(c => (newest > from && Version.Parse(c.Version) == newest) || (c.Important && Version.Parse(c.Version) == from)).ToList();
    }

    /// <summary>
    /// Versao de onde veio, quando a tela deve abrir agora; null quando nao.
    /// Abre uma vez por versao nova, nunca na primeira instalacao (as boas-vindas ja explicam).
    /// </summary>
    public static string? UpdatedFrom(string lastVersion, string currentVersion, bool onboardingDone) =>
        lastVersion == currentVersion || !onboardingDone ? null : lastVersion;
}
