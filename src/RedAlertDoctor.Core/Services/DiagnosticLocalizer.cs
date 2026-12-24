using RedAlertDoctor.Core.Models;

namespace RedAlertDoctor.Core.Services;

public sealed record LocalizedIssueText(
    string Category,
    string Title,
    string Finding,
    string Explanation,
    string? PrimaryFixLabel,
    string? SecondaryFixLabel);

public static class DiagnosticLocalizer
{
    private sealed record IssueTemplate(string Title, string Finding, string Explanation);

    private static readonly Dictionary<string, (string He, string Ru)> Categories = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Network & Hooks"] = ("רשת ותוספי חיבור", "Сеть и перехватчики"),
        ["Registry & Language"] = ("רג'יסטרי ושפה", "Реестр и язык"),
        ["Game Integrity & Patches"] = ("שלמות משחק ופאצ'ים", "Целостность игры и патчи"),
        ["Profiles & Cloud"] = ("פרופילים וענן", "Профили и облако"),
        ["Windows & Graphics"] = ("Windows וגרפיקה", "Windows и графика")
    };

    private static readonly Dictionary<string, (string He, string Ru)> FixLabels = new(StringComparer.OrdinalIgnoreCase)
    {
        ["enable_tacitus_ini"] = ("הפעל C&C:Online ב-Tacitus.ini", "Включить C&C:Online в Tacitus.ini"),
        ["enable_dsound"] = ("הפעל מחדש Data\\dsound.dll", "Включить Data\\dsound.dll"),
        ["disable_dsound"] = ("השהה dsound.dll (.disabled)", "Отключить dsound.dll (.disabled)"),
        ["create_mirror"] = ("צור תיקיית Mirror (~10MB)", "Создать NTFS-зеркало (~10 МБ)"),
        ["open_cco_site"] = ("פתח cnc-online.net", "Открыть cnc-online.net"),
        ["disable_winmm"] = ("השבת Data\\winmm.dll", "Отключить Data\\winmm.dll"),
        ["clean_ifeo"] = ("הסר ערכי IFEO שבורים", "Удалить сломанные IFEO"),
        ["repair_registry_lang"] = ("תקן רג'יסטרי ויישר שפה ({0})", "Починить реестр и язык ({0})"),
        ["disable_paul_dll"] = ("העבר paul.dll ל-paul.dll.disabled", "Переименовать paul.dll в .disabled"),
        ["repair_1128_113"] = ("הפעל מחדש 1.12.8 ב-1.13.SkuDef", "Включить 1.12.8 в 1.13.SkuDef"),
        ["create_1128_114"] = ("צור 1.14.SkuDef עמיד ל-Steam", "Создать 1.14.SkuDef (защита от Steam)"),
        ["enable_laa"] = ("הפעל פאץ' 4GB / LAA", "Включить патч 4GB / LAA"),
        ["sanitize_options"] = ("נקה Options.ini", "Очистить Options.ini"),
        ["apply_highdpi"] = ("החל תיקון High-DPI (ללא UAC)", "Применить High-DPI (без UAC)"),
        ["open_dx9_site"] = ("פתח הורדת DirectX 9", "Скачать DirectX 9"),
        ["swap_gpinfo"] = ("החלף gp.info עבור {0}", "Переключить gp.info для {0}"),
        ["open_bn_site"] = ("פתח ra3battle.net", "Открыть ra3battle.net"),
        ["align_bn_gamepath"] = ("יישר נתיב משחק ב-Battle.net", "Обновить путь игры в Battle.net"),
        ["disable_bn_cco_flag"] = ("החזר לשרתי Battle.net", "Вернуть серверы Battle.net"),
        ["set_bn_close_shutdown"] = ("הגדר סגירה מלאה ב-X", "Закрывать полностью по крестику"),
        ["stop_battlenet"] = ("סגור את RA3 Battle.net עכשיו", "Закрыть RA3 Battle.net"),
        ["restart_battlenet"] = ("הפעל מחדש RA3 Battle.net", "Перезапустить RA3 Battle.net"),
        ["clean_legacy_hosts"] = ("נטרל הפניות ישנות ב-hosts", "Отключить старые записи в hosts"),
        ["add_firewall_allow"] = ("הוסף כלל אישור בפיירוול", "Разрешить в брандмауэре"),
        ["clear_profile_readonly"] = ("הסר סימון 'לקריאה בלבד'", "Снять атрибут «Только чтение»"),
        ["pause_1128_for_bn"] = ("השהה SkuDef של 1.12.8 לבאטלנט", "Приостановить 1.12.8 SkuDef для Battle.net"),
        ["open_bn_folder"] = ("פתח תיקיית RA3BattleNet", "Открыть папку RA3BattleNet")
    };

    private static readonly Dictionary<string, (IssueTemplate He, IssueTemplate Ru)> IssueTemplates = new(StringComparer.OrdinalIgnoreCase)
    {
        ["D1_CCO_HEALTHY"] = (
            new("Tacitus (תוסף החיבור ל-C&C:Online)",
                "הקובץ Data\\dsound.dll פעיל עם EnableOnlineCCO = true.",
                "המשחק מוגדר לנתב בצורה נקייה את חיבורי GameSpy/FESL אל שרתי C&C:Online."),
            new("Tacitus (модуль C&C:Online)",
                "Data\\dsound.dll активен с параметром EnableOnlineCCO = true.",
                "Игра настроена для корректного подключения к серверам C&C:Online.")
        ),
        ["D1_CCO_INI_DISABLED"] = (
            new("מצב אונליין של Tacitus כבוי ב-Tacitus.ini",
                "הקובץ Data\\dsound.dll קיים, אך EnableOnlineCCO או TacitusEnabled מוגדר כ-false ב-Tacitus.ini.",
                "המשחק לא יתחבר ל-C&C:Online עד ש-EnableOnlineCCO = true."),
            new("Онлайн-режим Tacitus отключён в Tacitus.ini",
                "Data\\dsound.dll присутствует, но EnableOnlineCCO или TacitusEnabled = false в Tacitus.ini.",
                "Игра не будет перенаправлять трафик на C&C:Online, пока EnableOnlineCCO = true.")
        ),
        ["D1_CCO_DSOUND_DISABLED"] = (
            new("Tacitus (Data\\dsound.dll) מושבת כרגע",
                "נמצא קובץ Tacitus מושבת (dsound.dll.disabled / .bkp) במקום dsound.dll פעיל.",
                "ללא dsound.dll פעיל, המשחק מנסה להתחבר לשרתי EA הסגורים מ-2008."),
            new("Tacitus (Data\\dsound.dll) сейчас отключён",
                "Найден отключённый файл Tacitus (dsound.dll.disabled / .bkp) вместо активного dsound.dll.",
                "Без активного dsound.dll Red Alert 3 пытается подключиться к закрытым серверам EA 2008 года.")
        ),
        ["D1_CCO_MISSING"] = (
            new("Tacitus (C&C:Online) לא זוהה בתיקיית Data\\",
                "לא נמצא Data\\dsound.dll בהתקנה זו.",
                "התקן את Tacitus מתוך cnc-online.net כדי להתחבר ל-C&C:Online."),
            new("Tacitus (C&C:Online) не найден в папке Data\\",
                "Файл Data\\dsound.dll отсутствует в этой установке.",
                "Установите Tacitus с сайта cnc-online.net для игры на C&C:Online.")
        ),
        ["D1_BN_CONFLICT"] = (
            new("קריטי: Tacitus (dsound.dll) מתנגש עם RA3 Battle.net",
                "זוהה Data\\dsound.dll פעיל בתוך '{0}'.",
                "Windows טוען את Data\\dsound.dll אוטומטית גם כשמפעילים מ-RA3 Battle.net, מה שיוצר הזרקה כפולה עם NativeDll.dll ושובר התחברות בשתי הרשתות."),
            new("КРИТИЧНО: Tacitus (dsound.dll) конфликтует с RA3 Battle.net",
                "Обнаружен активный Data\\dsound.dll в '{0}'.",
                "Windows загружает Data\\dsound.dll даже при запуске из RA3 Battle.net, вызывая конфликт перехватчиков с NativeDll.dll и ломая вход в обе сети.")
        ),
        ["D1_BN_HEALTHY_MIRROR"] = (
            new("אין קונפליקט Tacitus עבור RA3 Battle.net",
                "תיקיית ה-Mirror המבודדת נקייה (ללא Data\\dsound.dll).",
                "לא תתרחש התנגשות DLL בעת הפעלה דרך RA3 Battle.net."),
            new("Нет конфликта Tacitus для RA3 Battle.net",
                "Изолированное NTFS-зеркало чистое (без Data\\dsound.dll).",
                "При запуске через RA3 Battle.net конфликтов DLL не будет.")
        ),
        ["D1_BN_HEALTHY_INPLACE"] = (
            new("אין קונפליקט Tacitus עבור RA3 Battle.net",
                "הקובץ Data\\dsound.dll לא קיים או מושהה; NativeDll.dll יכול לפעול בצורה נקייה.",
                "לא תתרחש התנגשות DLL בעת הפעלה דרך RA3 Battle.net."),
            new("Нет конфликта Tacitus для RA3 Battle.net",
                "Data\\dsound.dll отсутствует или отключён; NativeDll.dll может работать чисто.",
                "При запуске через RA3 Battle.net конфликтов DLL не будет.")
        ),
        ["D1_OFFLINE_INFO"] = (
            new("סטטוס תוסף Tacitus (אופליין)",
                "{0}",
                "קמפיין וסקירמיש עובדים בכל מצב; השבת את dsound.dll רק אם חווית קריסת תצוגת Overlay."),
            new("Статус модуля Tacitus (Офлайн)",
                "{0}",
                "Кампания и схватка работают в любом режиме; отключайте dsound.dll только при сбоях оверлея.")
        ),
        ["D2_DUPLICATE_PROXIES"] = (
            new("כפילות קבצי פרוקסי (dsound.dll + winmm.dll)",
                "גם Data\\dsound.dll (Tacitus) וגם Data\\winmm.dll (Cnc Online Proxy) פעילים במקביל.",
                "שני הקבצים מתערבים באותן כתובות רשת ו-SSL ושוברים לחלוטין את משחקי הרשת."),
            new("Дублирующиеся прокси-DLL (dsound.dll + winmm.dll)",
                "Одновременно активны Data\\dsound.dll (Tacitus) и Data\\winmm.dll (Cnc Online Proxy).",
                "Обе DLL перехватывают одни и те же сетевые функции, ломая сетевую игру.")
        ),
        ["D2_WINMM_NO_DELEGATE"] = (
            new("פרוקסי winmm.dll פעיל ללא העברה ל-Battle.net",
                "הקובץ Data\\winmm.dll פעיל, וב-config.json לא מוגדר ra3bn.delegate = true.",
                "הקובץ winmm.dll ינתב תעבורת GameSpy רחוק משרתי RA3 Battle.net."),
            new("Прокси winmm.dll активен без делегирования Battle.net",
                "Data\\winmm.dll активен, но в config.json не задано ra3bn.delegate = true.",
                "winmm.dll будет перенаправлять трафик GameSpy в обход RA3 Battle.net.")
        ),
        ["D2_HEALTHY"] = (
            new("בידוד קבצי פרוקסי DLL",
                "לא נמצאו קבצי פרוקסי מתנגשים (winmm.dll + dsound.dll).",
                "קיימת רק שכבת חיבור רשת אחת ונקייה."),
            new("Изоляция прокси-DLL",
                "Конфликтующих пар прокси-DLL (winmm.dll + dsound.dll) не обнаружено.",
                "Активен только один чистый сетевой слой.")
        ),
        ["D3_BAD_IFEO"] = (
            new("זוהה יירוט IFEO שבור או ישן ברג'יסטרי",
                "{0}",
                "ערך Debugger ב-Image File Execution Options על ra3_1.12.game (או לנתיב מחוק) חוטף את הפעלת המשחק לשתי הרשתות."),
            new("Обнаружен сломанный или устаревший перехват IFEO",
                "{0}",
                "Запись Debugger в Image File Execution Options для ra3_1.12.game (или на удалённый файл) ломает запуск игры для обеих сетей.")
        ),
        ["D3_HEALTHY_WITH_HOOK"] = (
            new("תוספי הפעלה (IFEO)",
                "חיבור לאנצ'ר תקין: {0}",
                "לא נמצאו ערכי Revora ישנים או שבורים שמיירטים את ra3_1.12.game."),
            new("Перехватчики запуска (IFEO)",
                "Корректный лаунчер: {0}",
                "Устаревших записей Revora или сломанных IFEO на ra3_1.12.game не найдено.")
        ),
        ["D3_HEALTHY_NONE"] = (
            new("תוספי הפעלה (IFEO)",
                "לא נמצאו ערכי IFEO מתנגשים.",
                "לא נמצאו ערכי Revora ישנים או שבורים שמיירטים את ra3_1.12.game."),
            new("Перехватчики запуска (IFEO)",
                "Конфликтующих записей IFEO не обнаружено.",
                "Устаревших записей Revora или сломанных IFEO на ra3_1.12.game не найдено.")
        ),
        ["D4_REG_MISMATCH"] = (
            new("חוסר התאמה ברג'יסטרי של EA או בחבילת השפה",
                "נתיב התקנה='{0}', שפת HKLM='{1}', שפת HKCU='{2}'; שפות מותקנות בתיקייה: {3}.",
                "חוסר התאמה בין חבילת השפה לרג'יסטרי של EA גורם לקריסות הפעלה או טקסטים חסרים."),
            new("Несоответствие реестра EA или языкового пакета",
                "Install Dir='{0}', язык HKLM='{1}', HKCU='{2}'; найденные SkuDef: {3}.",
                "Несоответствие языкового пакета и реестра EA вызывает ошибки запуска или пропажу текста.")
        ),
        ["D4_REG_HEALTHY"] = (
            new("יישור רג'יסטרי ושפת המשחק (EA)",
                "נתיב ההתקנה תקין; שפת המשחק תואמת ({0}).",
                "ערכי הרג'יסטרי תואמים לקבצי השפה המותקנים."),
            new("Реестр EA и язык игры",
                "Путь установки корректен; язык согласован ({0}).",
                "Записи реестра соответствуют установленному языковому пакету.")
        ),
        ["D4_PAUL"] = (
            new("קובץ SecuROM ישן (paul.dll) בתוך התקנת Steam",
                "זוהה Data\\paul.dll בתוך התקנת Steam.",
                "חבילות שפה ישנות של גרסת הדיסק שמות paul.dll שדוחה את מפתח Steam וגורם לשגיאת 'Invalid CD-Key'."),
            new("Дисковый SecuROM (paul.dll) в Steam-версии",
                "Обнаружен Data\\paul.dll внутри установки Steam.",
                "Старые языковые пакеты добавляют paul.dll (SecuROM), который вызывает ошибку 'Invalid CD-Key' в Steam.")
        ),
        ["D5_112_MISSING"] = (
            new("חסר הקובץ Data\\ra3_1.12.game",
                "הקובץ Data\\ra3_1.12.game לא נמצא.",
                "RA3 Battle.net דורש גרסה 1.12 בדיוק (טבלת הכתובות של NativeDll נכשלת בגרסה 1.13)."),
            new("Отсутствует Data\\ra3_1.12.game",
                "Файл Data\\ra3_1.12.game не найден.",
                "RA3 Battle.net строго требует версию 1.12 (таблица адресов NativeDll не работает на 1.13).")
        ),
        ["D5_1128_INACTIVE"] = (
            new("פאץ' הקהילה 1.12.8 מותקן אך כבוי (אופס ע\"י Steam Verify?)",
                "הקובץ CommunityPatch\\RA3_.SkuDef קיים, אך RA3_{0}_1.13.SkuDef לא טוען אותו.",
                "בדיקת תקינות קבצים ב-Steam מאפסת את קובץ ה-1.13.SkuDef למקורי ומשאירה את הפאץ' מנותק."),
            new("Community Patch 1.12.8 установлен, но отключён (сброшен Steam?)",
                "CommunityPatch\\RA3_.SkuDef существует, но RA3_{0}_1.13.SkuDef его не подключает.",
                "Проверка целостности Steam сбрасывает 1.13.SkuDef на стандартный, отключая патч сообщества.")
        ),
        ["D5_1128_ACTIVE_114"] = (
            new("פאץ' הקהילה 1.12.8 פעיל",
                "פעיל דרך קובץ RA3_{0}_1.14.SkuDef העמיד בפני איפוס של Steam.",
                "פאץ' הקהילה 1.12.8 מחובר בצורה תקינה למשחק."),
            new("Community Patch 1.12.8 активен",
                "Активен через защищённый от Steam файл RA3_{0}_1.14.SkuDef.",
                "Патч сообщества 1.12.8 корректно подключён к игре.")
        ),
        ["D5_1128_ACTIVE_113"] = (
            new("פאץ' הקהילה 1.12.8 פעיל",
                "פעיל דרך הקובץ RA3_{0}_1.13.SkuDef.",
                "פאץ' הקהילה 1.12.8 מחובר למשחק (מומלץ להוסיף 1.14.SkuDef לעמידות מול Steam Verify)."),
            new("Community Patch 1.12.8 активен",
                "Активен через RA3_{0}_1.13.SkuDef.",
                "Патч сообщества 1.12.8 подключён (рекомендуется добавить 1.14.SkuDef для защиты от Steam).")
        ),
        ["D6_LAA_HEALTHY"] = (
            new("תמיכת זיכרון 4GB / Large Address Aware (LAA)",
                "הדגל 4GB/LAA פעיל על Data\\ra3_1.12.game (0x0020).",
                "מאפשר ל-RA3 להשתמש בעד 4GB RAM במקום 2GB ומונע קריסות זיכרון במפות גדולות ומודים כמו Corona."),
            new("Патч памяти 4GB / Large Address Aware (LAA)",
                "Флаг 4GB/LAA включён для Data\\ra3_1.12.game (0x0020).",
                "Позволяет RA3 использовать до 4 ГБ ОЗУ вместо 2 ГБ, предотвращая вылеты в Corona и на больших картах.")
        ),
        ["D6_LAA_OFF"] = (
            new("דגל 4GB / LAA כבוי על ra3_1.12.game",
                "הקובץ Data\\ra3_1.12.game מוגבל כרגע ל-2GB זיכרון.",
                "הפעלת פאץ' 4GB מונעת קריסות במודים כבדים (Corona, RA3E) ובמפות 6–8 שחקנים."),
            new("Флаг 4GB / LAA отключён для ra3_1.12.game",
                "Data\\ra3_1.12.game ограничен 2 ГБ ОЗУ.",
                "Включение флага 4GB предотвращает вылеты в тяжёлых модах (Corona, RA3E) и на картах 6–8 игроков.")
        ),
        ["D7_NON_ASCII"] = (
            new("תווים לא-אנגליים (עברית/רוסית/סינית) בנתיב המשחק",
                "זוהה נתיב עם תווים לא-ASCII: '{0}'.",
                "מנוע המשחק מ-2008 נכשל בטעינת מפות ומודים כשיש תווים בעברית או יוניקוד בנתיב התיקייה. מומלץ להעביר לנתיב באנגלית בלבד."),
            new("Нелатинские символы в пути к игре / SkuDef",
                "Обнаружен путь с не-ASCII символами: '{0}'.",
                "Движок RA3 2008 года часто не загружает карты и моды при наличии кириллицы/Unicode в пути. Переместите игру в путь на латинице.")
        ),
        ["D7_HEALTHY"] = (
            new("בדיקת תקינות נתיב התקנה (ASCII)",
                "נתיב המשחק ושמות קבצי ה-.SkuDef כתובים בתווי אנגלית תקינים.",
                "לא צפויות שגיאות טעינת נתיבים או קידוד."),
            new("Проверка пути установки (ASCII)",
                "Путь игры и имена файлов .SkuDef содержат только безопасные ASCII-символы.",
                "Ошибок кодировки при загрузке карт и модов не ожидается.")
        ),
        ["D8_BROKEN"] = (
            new("הגדרות רשת שבורות ב-'{0}\\Options.ini'",
                "{1}",
                "ערכים ישנים של GameSpyIPAddress או FirewallPortOverride חוסמים לעיתים קרובות כניסה ללובים ומשחקים."),
            new("Проблемные сетевые настройки в '{0}\\Options.ini'",
                "{1}",
                "Устаревшие GameSpyIPAddress или FirewallPortOverride часто блокируют подключение к лобби и матчам.")
        ),
        ["D8_HEALTHY"] = (
            new("קובץ Options.ini של הפרופיל הפעיל ('{0}')",
                "לא נמצאו ערכי GameSpyIPAddress או FirewallPortOverride תקועים.",
                "הגדרות הרשת של הפרופיל הפעיל נקיות ותקינות."),
            new("Options.ini активного профиля ('{0}')",
                "Устаревших записей GameSpyIPAddress или FirewallPortOverride не найдено.",
                "Сетевые настройки активного профиля в порядке.")
        ),
        ["D9_DPI_MISSING"] = (
            new("תיקון קנה-מידה High-DPI לא מוגדר",
                "דגל התאימות HIGHDPIAWARE אינו מוגדר עבור ra3_1.12.game.",
                "הגדרה זו מונעת קריסות 'Pure Virtual Function Called' בעת שינוי רזולוציה במסכי 1440p/4K או עם קנה-מידה ב-Windows."),
            new("Не задано переопределение High-DPI",
                "Флаг совместимости HIGHDPIAWARE не задан для ra3_1.12.game.",
                "Помогает избежать вылетов 'Pure Virtual Function Called' при смене разрешения на экранах 1440p/4K.")
        ),
        ["D9_DPI_HEALTHY"] = (
            new("תאימות High-DPI",
                "דגל HIGHDPIAWARE מוגדר כנדרש עבור ra3_1.12.game.",
                "מוגן מקריסות רזולוציה הנובעות מהגדלת תצוגה של Windows."),
            new("Совместимость High-DPI",
                "Флаг HIGHDPIAWARE настроен для ra3_1.12.game.",
                "Защищено от вылетов при масштабировании экрана в Windows.")
        ),
        ["D9_DX9_MISSING"] = (
            new("חסרה ספריית DirectX 9 (d3dx9_35.dll)",
                "הקובץ d3dx9_35.dll לא נמצא ב-Windows או בתיקיית המשחק.",
                "Red Alert 3 דורש את חבילת DirectX End-User Runtimes (June 2010) כדי לעלות ב-Windows 10/11."),
            new("Отсутствует DirectX 9 Runtime (d3dx9_35.dll)",
                "Файл d3dx9_35.dll не найден в системе или папке игры.",
                "Для запуска Red Alert 3 в Windows 10/11 требуется DirectX End-User Runtimes (June 2010).")
        ),
        ["D9_OVERLAY"] = (
            new("המלצת יציבות לשכבות גרפיקה (DXVK + Tacitus + Steam)",
                "גם DXVK (d3d9.dll) וגם Tacitus (dsound.dll ImGui) פעילים בהתקנת Steam זו.",
                "מומלץ לכבות את 'Enable the Steam Overlay while in-game' בהגדרות המשחק ב-Steam כדי למנוע תקיעות ב-Alt-Tab וקריסות Access Violation."),
            new("Рекомендация по оверлеям (DXVK + Tacitus + Steam)",
                "В этой установке Steam одновременно активны DXVK (d3d9.dll) и Tacitus (dsound.dll ImGui).",
                "Рекомендуется отключить оверлей Steam в свойствах RA3, чтобы избежать зависаний при Alt-Tab и вылетов.")
        ),
        ["D10_GP_STALE"] = (
            new("קובץ Data\\gp.info מיושן מהרשת השנייה",
                "הקובץ Data\\gp.info משויך כרגע אל {0} ולא אל {1}.",
                "מטמון מזהה GameSpy מהרשת השנייה עלול לגרום לבעיות כינוי או התחברות."),
            new("Устаревший Data\\gp.info от другой сети",
                "Data\\gp.info сейчас принадлежит сети {0}, а не {1}.",
                "Кэшированный профиль GameSpy от другой сети может мешать входу в систему.")
        ),
        ["D10_CLOUD"] = (
            new("קונפליקט סנכרון ממתין ב-Steam Cloud (AppID 17480)",
                "הלוג cloud_log.txt של Steam מראה Sync Conflict לא פתור עבור Red Alert 3.",
                "קורה כשהמשחק מופעל מחוץ ל-Steam (כמו מ-Battle.net). פתח את Steam -> Red Alert 3 -> לחץ על סטטוס הענן ובחר 'Local Save'."),
            new("Конфликт синхронизации Steam Cloud (AppID 17480)",
                "В cloud_log.txt Steam зафиксирован неразрешённый конфликт для Red Alert 3.",
                "Возникает при запуске вне Steam (например, из Battle.net). В Steam выберите «Локальное сохранение».")
        ),
        ["D11_MISSING"] = (
            new("לקוח RA3 Battle.net לא נמצא",
                "לא אותר Ra3.BattleNet.Desktop.exe ב-%LOCALAPPDATA%\\Programs\\RA3BattleNet או ברג'יסטרי.",
                "התקן את RA3 Battle.net מתוך ra3battle.net."),
            new("Клиент RA3 Battle.net не найден",
                "Ra3.BattleNet.Desktop.exe не найден в %LOCALAPPDATA%\\Programs\\RA3BattleNet или реестре.",
                "Установите клиент RA3 Battle.net с сайта ra3battle.net.")
        ),
        ["D11_PATH_MISMATCH"] = (
            new("נתיב המשחק ב-RA3 Battle.net אינו תואם",
                "הקובץ Settings.json של באטלנט מצביע אל '{0}' במקום אל '{1}'.",
                "יישור GamePath מבטיח ש-RA3 Battle.net יפעיל בדיוק את התיקייה הנקייה שהדוקטור הכין."),
            new("Несовпадение пути игры в RA3 Battle.net",
                "Settings.json указывает на '{0}' вместо '{1}'.",
                "Обновление GamePath гарантирует запуск чистой папки, проверенной Доктором.")
        ),
        ["D11_HEALTHY"] = (
            new("לקוח RA3 Battle.net ו-NativeDll",
                "זוהה {0} (NativeDll: {1}) מכוון לתיקיית היעד הנכונה.",
                "לקוח RA3 Battle.net מותקן ומוגדר כראוי."),
            new("Клиент RA3 Battle.net и NativeDll",
                "Найден {0} (NativeDll: {1}), путь настроен верно.",
                "Клиент RA3 Battle.net установлен и настроен на нужную папку.")
        ),
        ["D11_CCO_FLAG"] = (
            new("RA3 Battle.net מכוון בטעות ל-'Connect to C&C:Online'",
                "בקובץ RA3BattleNetData\\Settings.json מוגדר ConnectToCncOnline = true.",
                "כל עוד אפשרות זו דלוקה, לקוח Battle.net מנתב אותך ל-C&C:Online במקום לשרתי Battle.net."),
            new("В RA3 Battle.net включено «Connect to C&C:Online»",
                "В RA3BattleNetData\\Settings.json задано ConnectToCncOnline = true.",
                "При включённой опции клиент Battle.net перенаправляет игру на C&C:Online вместо Battle.net.")
        ),
        ["D11_TRAY_MINIMIZE"] = (
            new("RA3 Battle.net מתמזער למגש המערכת בסגירה (מלכודת הזרקה ברקע)",
                "בקובץ Settings.json מוגדר ShutdownWhenCloseWindow = '{0}'.",
                "אם באטלנט נשאר ממוזער במגש המערכת אחרי לחיצה על X, הוא ממשיך להזריק NativeDll.dll לתוך C&C:Online. שינוי ל-'shutdown' מבטיח יציאה מלאה."),
            new("RA3 Battle.net сворачивается в трей при закрытии (риск автоинжекции)",
                "В Settings.json задано ShutdownWhenCloseWindow = '{0}'.",
                "Если клиент остаётся в трее после нажатия X, его фоновый инжектор внедряет NativeDll.dll в C&C:Online. Переключите на 'shutdown'.")
        ),
        ["D11_TRAY_ASK"] = (
            new("פעולת סגירה של RA3 Battle.net מוגדרת ל-'שאל תמיד' (alwaysask)",
                "בקובץ Settings.json מוגדר ShutdownWhenCloseWindow = '{0}'.",
                "אם תבחר למזער למגש במקום לצאת, שירות הרקע של באטלנט ימשיך להזריק NativeDll.dll לתוך C&C:Online. הגדרה ל-'shutdown' מונעת טעויות."),
            new("Закрытие RA3 Battle.net настроено на запрос ('alwaysask')",
                "В Settings.json задано ShutdownWhenCloseWindow = '{0}'.",
                "Если свернуть клиент в трей вместо выхода, фоновый инжектор будет мешать C&C:Online. Режим 'shutdown' исключает эту ошибку.")
        ),
        ["D12_GAME_RUNNING"] = (
            new("Red Alert 3 פועל כרגע ברקע",
                "זוהה תהליך משחק פעיל: {0}.",
                "Windows נועל את Data\\dsound.dll וקבצי פרופיל בזמן שהמשחק פתוח. סגור את המשחק לפני החלפת רשת או תיקון קבצים."),
            new("Red Alert 3 сейчас запущен",
                "Обнаружен активный процесс игры: {0}.",
                "Windows блокирует Data\\dsound.dll и файлы профиля во время работы игры. Закройте игру перед переключением сети.")
        ),
        ["D12_BN_RUNNING"] = (
            new("קריטי: RA3 Battle.net רץ ברקע (מזריק NativeDll.dll אוטומטית!)",
                "זוהו תהליכי Battle.net פעילים: {0}.",
                "לקוח RA3 Battle.net מריץ שירות רקע שסורק כל חלון ra3_1.12.game ומזריק אליו NativeDll.dll — גם כשמפעילים מ-Steam ל-C&C:Online וגם עם Mirror! זה יוצר התנגשות חזיתית עם Tacitus. סגור את Battle.net לפני משחק ב-C&C:Online."),
            new("КРИТИЧНО: RA3 Battle.net работает в фоне (автоинжекция NativeDll.dll!)",
                "Обнаружены процессы Battle.net: {0}.",
                "Клиент RA3 Battle.net в фоне отслеживает любые окна ra3_1.12.game и автоматически внедряет NativeDll.dll — даже при запуске из Steam для C&C:Online! Закройте Battle.net перед игрой на C&C:Online.")
        ),
        ["D12_BN_HEALTHY"] = (
            new("בידוד ממזריק רקע של Battle.net",
                "לקוח RA3 Battle.net אינו רץ ברקע.",
                "שום הזרקת NativeDll.dll ברקע לא תפריע ל-C&C:Online או למשחק אופליין."),
            new("Изоляция от фонового инжектора Battle.net",
                "Клиент RA3 Battle.net не запущен в фоне.",
                "Фоновая инжекция NativeDll.dll не помешает C&C:Online или офлайн-игре.")
        ),
        ["D12_BN_STALE"] = (
            new("RA3 Battle.net צריך הפעלה מחדש לטעינת ה-GamePath המעודכן",
                "התהליך Ra3.BattleNet.Desktop.exe הופעל לפני שהקובץ Settings.json עודכן.",
                "לקוח שכבר פתוח שומר בזיכרון את נתיב המשחק הישן ועלול לדרוס את Settings.json בסגירה. הפעל מחדש את Battle.net כדי שיטען את ה-Mirror הנקי."),
            new("Требуется перезапуск RA3 Battle.net для загрузки нового GamePath",
                "Ra3.BattleNet.Desktop.exe был запущен до последнего изменения Settings.json.",
                "Уже запущенный клиент хранит старый GamePath в памяти и может перезаписать Settings.json при выходе. Перезапустите его.")
        ),
        ["D13_HOSTS_DIRTY"] = (
            new("נמצאו הפניות GameSpy / EA ישנות בקובץ ה-hosts של Windows",
                "נמצאו {0} הפניות פעילות בקובץ hosts: {1}.",
                "הפניות ישנות של Revora/GameSpy בקובץ hosts משבשות DNS עבור C&C:Online ו-RA3 Battle.net וגורמות לשגיאות התחברות."),
            new("Найдены устаревшие записи GameSpy / EA в файле hosts Windows",
                "Найдено активных записей hosts ({0}): {1}.",
                "Старые перенаправления Revora/GameSpy в hosts ломают DNS для C&C:Online и RA3 Battle.net.")
        ),
        ["D13_HOSTS_HEALTHY"] = (
            new("קובץ ה-hosts של Windows נקי",
                "לא נמצאו הפניות ישנות של GameSpy / EA / Revora בקובץ hosts.",
                "פתרון ה-DNS עבור C&C:Online ו-RA3 Battle.net פועל ללא הפרעות."),
            new("Файл hosts Windows чист",
                "Устаревших записей GameSpy / EA / Revora в файле hosts не обнаружено.",
                "Разрешение DNS для C&C:Online и RA3 Battle.net работает без помех.")
        ),
        ["D14_FW_MISSING_MIRROR"] = (
            new("חסר כלל Windows Firewall עבור ra3_1.12.game בתיקיית ה-Mirror",
                "לא נמצא כלל אישור (Allow) ב-Windows Firewall עבור '{0}'.",
                "מכיוון שה-Mirror יוצר נתיב קובץ חדש ומשחקי הרשת עובדים ב-P2P/NAT, הוספת כלל אישור מונעת תקיעות בהצטרפות לחדרים."),
            new("Нет правила брандмауэра Windows для ra3_1.12.game в зеркале",
                "Не найдено разрешающего правила брандмауэра для '{0}'.",
                "Зеркало создаёт новый путь к файлу; добавление разрешающего правила предотвращает сбои NAT и подключения к комнатам.")
        ),
        ["D14_FW_MISSING"] = (
            new("לא נמצא כלל Allow מפורש ב-Windows Firewall עבור ra3_1.12.game",
                "לא נמצא כלל אישור פעיל ב-Windows Firewall עבור '{0}'.",
                "הוספת כלל אישור מפורש מונעת חסימה שקטה של תעבורת P2P/NAT במשחקי רשת."),
            new("Нет явного правила брандмауэра Windows для ra3_1.12.game",
                "Не найдено активного разрешающего правила для '{0}'.",
                "Явное разрешающее правило предотвращает скрытую блокировку P2P/NAT трафика в сетевой игре.")
        ),
        ["D14_FW_HEALTHY"] = (
            new("כלל Windows Firewall עבור ra3_1.12.game",
                "נמצא כלל אישור (Allow) פעיל ב-Windows Firewall עבור נתיב ra3_1.12.game זה.",
                "חומת האש של Windows לא תחסום תעבורת P2P/NAT במשחקי רשת."),
            new("Правило брандмауэра Windows для ra3_1.12.game",
                "Найдено активное разрешающее правило брандмауэра для этого ra3_1.12.game.",
                "Брандмауэр Windows не будет блокировать сетевой P2P/NAT трафик.")
        ),
        ["D2_ROOT_PROXY"] = (
            new("קובץ פרוקסי {0} חריג בתיקייה הראשית של המשחק",
                "נמצא {0} בתיקיית השורש (מחוץ לתיקיית Data\\).",
                "קובץ פרוקסי בתיקיית השורש עלול ליירט את המשחק ולהתנגש עם RA3 Battle.net."),
            new("Лишний прокси-файл {0} в корневой папке игры",
                "Файл {0} найден в корневой папке (вне Data\\).",
                "Прокси-DLL в корне игры может конфликтовать с RA3 Battle.net.")
        ),
        ["D5_BN_CP_CONFLICT"] = (
            new("קריטי: פאץ' הקהילה 1.12.8 (SkuDef) פעיל בתיקיית Battle.net",
                "נמצאו קבצי SkuDef של פאץ' הקהילה: {0}.",
                "RA3 Battle.net דורש גרסה 1.12 מקורית; טעינת פאץ' 1.12.8 בבאטלנט גורמת לשגיאת גרסה ומונעת כניסה לחדרים. הפעל Zero-Conflict Mirror (הכי מומלץ!) או השהה קבצים אלה."),
            new("КРИТИЧНО: Community Patch 1.12.8 (SkuDef) активен в папке Battle.net",
                "Найдены SkuDef патча сообщества: {0}.",
                "RA3 Battle.net требует чистую версию 1.12; загрузка 1.12.8 вызывает несовпадение версий. Включите NTFS-зеркало или приостановите эти SkuDef.")
        ),
        ["D11_NATIVEDLL_MISSING"] = (
            new("קריטי: NativeDll.dll של RA3 Battle.net חסר (נמחק ע\"י אנטי-וירוס?)",
                "הקובץ NativeDll.dll לא נמצא בתוך '{0}'.",
                "ללא NativeDll.dll, לקוח RA3 Battle.net לא יכול להתחבר לשרתים. Windows Defender או אנטי-וירוס מוחקים אותו לעיתים קרובות — שחזר אותו מהסגר, הוסף החרגה לתיקיית RA3BattleNet והפעל את באטלנט מחדש."),
            new("КРИТИЧНО: Отсутствует NativeDll.dll (удалён антивирусом?)",
                "Файл NativeDll.dll не найден в '{0}'.",
                "Без NativeDll.dll RA3 Battle.net не может подключиться к серверам. Windows Defender часто отправляет его в карантин — восстановите файл, добавьте папку в исключения и перезапустите клиент.")
        ),
        ["D15_READONLY"] = (
            new("סימון 'לקריאה בלבד' (Read-Only) תקוע על קבצי פרופיל של RA3",
                "זוהו קבצים לקריאה בלבד: {0}.",
                "כאשר directory.ini, Options.ini או ProfileData.ini מסומנים כ-Read-Only, המשחק מתעלם בשקט משינויי גרפיקה, החלפת פרופיל ושמירות קמפיין."),
            new("Атрибут «Только чтение» на файлах профиля RA3",
                "Найдены файлы только для чтения: {0}.",
                "Когда directory.ini, Options.ini или ProfileData.ini защищены от записи, игра молча сбрасывает графику, смену профиля и сохранения.")
        )
    };

    public static IReadOnlyCollection<string> AllVariantKeys => IssueTemplates.Keys;

    public static LocalizedIssueText LocalizeIssue(DiagnosticIssue issue, AppLanguage lang)
    {
        if (lang == AppLanguage.English || string.IsNullOrWhiteSpace(issue.VariantKey))
        {
            return new LocalizedIssueText(
                issue.Category,
                issue.Title,
                issue.Finding,
                issue.Explanation,
                issue.PrimaryFixLabel,
                issue.SecondaryFixLabel);
        }

        var cat = LocalizeCategory(issue.Category, lang);
        string title = issue.Title;
        string finding = issue.Finding;
        string explanation = issue.Explanation;

        if (IssueTemplates.TryGetValue(issue.VariantKey, out var pair))
        {
            var tpl = lang == AppLanguage.Hebrew ? pair.He : pair.Ru;
            var args = issue.FormatArgs ?? [];
            title = SafeFormat(tpl.Title, args);
            finding = SafeFormat(tpl.Finding, args);
            explanation = SafeFormat(tpl.Explanation, args);
        }

        var primaryLabel = LocalizeFixLabel(issue.PrimaryFixId, issue.PrimaryFixLabel, issue.ExtraArg, lang);
        var secondaryLabel = LocalizeFixLabel(issue.SecondaryFixId, issue.SecondaryFixLabel, issue.ExtraArg, lang);

        return new LocalizedIssueText(cat, title, finding, explanation, primaryLabel, secondaryLabel);
    }

    public static string LocalizeCategory(string category, AppLanguage lang)
    {
        if (lang == AppLanguage.English) return category;
        if (Categories.TryGetValue(category, out var pair))
            return lang == AppLanguage.Hebrew ? pair.He : pair.Ru;
        return category;
    }

    public static string? LocalizeFixLabel(string? fixId, string? fallback, string? extraArg, AppLanguage lang)
    {
        if (string.IsNullOrWhiteSpace(fixId) || lang == AppLanguage.English)
            return fallback;

        if (FixLabels.TryGetValue(fixId, out var pair))
        {
            var tpl = lang == AppLanguage.Hebrew ? pair.He : pair.Ru;
            return SafeFormat(tpl, [extraArg ?? ""]);
        }

        return fallback;
    }

    public static string LocalizeCampaignSummary(CampaignProgress progress, AppLanguage lang) =>
        lang switch
        {
            AppLanguage.Hebrew => $"בעלות הברית {progress.Allied}/9 · האימפריה {progress.Empire}/9 · סובייטים {progress.Soviet}/9",
            AppLanguage.Russian => $"Альянс {progress.Allied}/9 · Империя {progress.Empire}/9 · СССР {progress.Soviet}/9",
            _ => progress.Summary
        };

    public static string LocalizeNetworkTag(string tag, AppLanguage lang)
    {
        if (lang == AppLanguage.English) return tag;
        if (tag.Equals("Unassigned", StringComparison.OrdinalIgnoreCase))
            return lang == AppLanguage.Hebrew ? "לא משויך" : "Не назначен";
        if (tag.Equals("Both", StringComparison.OrdinalIgnoreCase))
            return lang == AppLanguage.Hebrew ? "שתי הרשתות" : "Обе сети";
        return tag;
    }

    public static string LocalizeResolution(string res, AppLanguage lang)
    {
        if (lang == AppLanguage.English) return res;
        if (res.Equals("Default", StringComparison.OrdinalIgnoreCase))
            return lang == AppLanguage.Hebrew ? "ברירת מחדל" : "По умолчанию";
        return res;
    }

    private static string SafeFormat(string template, string[] args)
    {
        if (args.Length == 0) return template;
        try { return string.Format(template, args); }
        catch { return template; }
    }
}
