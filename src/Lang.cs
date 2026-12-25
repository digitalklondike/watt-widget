using System;
using System.Collections.Generic;
using System.Globalization;

namespace WattWidget
{
    /// <summary>All texts of the program. Columns: Russian, English, Ukrainian.</summary>
    public static class L
    {
        public static readonly string[] Codes = { "ru", "en", "uk" };
        static int column;

        public static CultureInfo Culture { get; private set; }
        static L() { Culture = CultureInfo.GetCultureInfo("ru-RU"); }

        public static void Use(string code)
        {
            column = Math.Max(0, Array.IndexOf(Codes, code));
            Culture = CultureInfo.GetCultureInfo(new[] { "ru-RU", "en-US", "uk-UA" }[column]);
        }

        /// <summary>The language Windows itself speaks, English if the program does not know it.</summary>
        public static string OfWindows()
        {
            string code = CultureInfo.InstalledUICulture.TwoLetterISOLanguageName, mine = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            return Array.IndexOf(Codes, mine) >= 0 ? mine : Array.IndexOf(Codes, code) >= 0 ? code : "en";
        }

        public static string T(string key) { return Texts[key][column]; }
        public static string T(string key, params object[] args) { return string.Format(Culture, T(key), args); }
        public static IEnumerable<string> Keys { get { return Texts.Keys; } }

        static readonly Dictionary<string, string[]> Texts = new Dictionary<string, string[]>
        {
            // Widget
            { "wBoth",         new[] { "Процессор + видеокарта", "Processor + graphics card", "Процесор + відеокарта" } },
            { "wCpu",          new[] { "Только процессор", "Processor only", "Лише процесор" } },
            { "wGpu",          new[] { "Только видеокарта", "Graphics card only", "Лише відеокарта" } },
            { "wNone",         new[] { "Нет датчиков мощности", "No power sensors", "Немає датчиків потужності" } },
            { "battery",     new[] { "От батареи", "From the battery", "Від батареї" } },
            { "psuShort",      new[] { "Блок питания: не меньше {0}", "Power supply: at least {0}", "Блок живлення: не менше {0}" } },
            { "ofWatts",     new[] { "из {0} Вт", "of {0} W", "з {0} Вт" } },
            { "w",           new[] { "Вт", "W", "Вт" } },
            { "cpu",         new[] { "Процессор", "Processor", "Процесор" } },
            { "gpu",         new[] { "Видеокарта", "Graphics", "Відеокарта" } },
            { "ram",         new[] { "Память", "Memory", "Пам'ять" } },
            { "ramShort",    new[] { "ОЗУ", "RAM", "ОЗП" } },
            { "ramUsed",     new[] { "{0:0.0} из {1:0} ГБ", "{0:0.0} of {1:0} GB", "{0:0.0} з {1:0} ГБ" } },
            { "hot",         new[] { "Горячо", "Hot", "Гаряче" } },
            { "overheat",    new[] { "Перегрев", "Overheating", "Перегрів" } },
            { "nosensor",    new[] { "нет датчика", "no sensor", "немає датчика" } },
            { "ramHigh",     new[] { "Мало места: {0}", "Running low: {0}", "Мало місця: {0}" } },
            { "ramFull",     new[] { "Почти всё занято: {0}", "Almost full: {0}", "Майже все зайнято: {0}" } },
            { "psuHigh",     new[] { "Высокая нагрузка", "High load", "Високе навантаження" } },
            { "psuFull",     new[] { "Блок питания на пределе", "Power supply at its limit", "Блок живлення на межі" } },

            // Who loads it
            { "looking",     new[] { "Смотрю…", "Looking…", "Дивлюся…" } },
            { "nobody",      new[] { "Сейчас почти никто", "Almost nothing right now", "Зараз майже ніхто" } },
            { "goTo",        new[] { "Перейти", "Go to", "Перейти" } },
            { "no",          new[] { "Нет", "No", "Ні" } },
            { "end",         new[] { "Завершить", "End", "Завершити" } },
            { "leave",       new[] { "Оставить", "Leave", "Залишити" } },
            { "willLose", new[] { "Без сохранения", "Without saving", "Без збереження" } },
            { "closing",     new[] { "Закрываю {0}…", "Closing {0}…", "Закриваю {0}…" } },
            { "closed",      new[] { "Закрыто: {0}", "Closed: {0}", "Закрито: {0}" } },
            { "waitsForYou", new[] { "Ждёт ответа", "Waits for you", "Чекає на відповідь" } },
            { "inBackground", new[] { "Работает в фоне", "Still running", "Працює у фоні" } },
            { "needsAdmin", new[] { "Нужны права администратора", "Needs an administrator", "Потрібні права адміністратора" } },
            { "heats",       new[] { "Греет {0}", "{0} heats it up", "Гріє {0}" } },
            { "loads",       new[] { "Давно грузит {0}", "{0} is working hard", "Давно навантажує {0}" } },
            { "cannotTell",  new[] { "Windows этого не сообщает", "Windows does not tell", "Windows цього не повідомляє" } },
            { "show",        new[] { "Показать", "Show", "Показати" } },
            { "cpuBlame",    new[] { "Больше всего грузит {0}: {1}%. Закрой программу или проверь кулер.",
                                     "{0} loads it most: {1}%. Close it or check the cooler.",
                                     "Найбільше навантажує {0}: {1}%. Закрий програму або перевір кулер." } },
            { "gpuBlame",    new[] { "Больше всего грузит {0}: {1}%. Снизь настройки графики или проверь вентиляторы.",
                                     "{0} loads it most: {1}%. Lower the graphics settings or check the fans.",
                                     "Найбільше навантажує {0}: {1}%. Знизь налаштування графіки або перевір вентилятори." } },

            // Processor temperature
            { "turnOn",      new[] { "Включить", "Turn on", "Увімкнути" } },
            { "tTitle",      new[] { "Температура процессора", "Processor temperature", "Температура процесора" } },
            { "tAbout",      new[] { "Виджет может сам читать датчик в процессоре. Другие программы для этого не нужны.", "The widget can read the sensor inside the processor itself. No other programs are needed.", "Віджет може сам читати датчик у процесорі. Інші програми для цього не потрібні." } },
            { "tHow",        new[] { "Windows пускает к датчику только через драйвер. Виджет скачает открытый драйвер PawnIO и поставит службу, которая читает только температуру. Windows один раз спросит разрешение. Некоторым античитам драйверы могут не нравиться. Выключить и удалить всё можно в настройках.",
                                     "Windows allows access to the sensor only through a driver. The widget will download the open PawnIO driver and install a service that reads only the temperature. Windows will ask for permission once. Some anti-cheat programs may dislike drivers. You can turn it off and remove everything in the settings.",
                                     "Windows пускає до датчика лише через драйвер. Віджет завантажить відкритий драйвер PawnIO і встановить службу, яка читає лише температуру. Windows один раз запитає дозвіл. Деяким античитам драйвери можуть не подобатися. Вимкнути й видалити все можна в налаштуваннях." } },
            { "tHowReady",   new[] { "Нужный драйвер PawnIO на компьютере уже есть. Виджет добавит только службу, которая читает температуру. Windows один раз спросит разрешение. Выключить её можно в настройках.",
                                     "The PawnIO driver it needs is already on this computer. The widget will only add a service that reads the temperature. Windows will ask for permission once. You can turn it off in the settings.",
                                     "Потрібний драйвер PawnIO на комп'ютері вже є. Віджет додасть лише службу, яка читає температуру. Windows один раз запитає дозвіл. Вимкнути її можна в налаштуваннях." } },
            { "tLater",      new[] { "Не сейчас", "Not now", "Не зараз" } },
            { "tWorking",    new[] { "Включаю…", "Turning on…", "Вмикаю…" } },
            { "tAgain",      new[] { "Попробовать ещё раз", "Try again", "Спробувати ще раз" } },
            { "tDeclined",   new[] { "Без разрешения Windows не получится.", "It does not work without permission from Windows.", "Без дозволу Windows не вийде." } },
            { "tDeclinedMore", new[] { "Всё остальное в виджете работает и так.", "Everything else in the widget works anyway.", "Усе інше у віджеті працює і так." } },
            { "tNoDownload", new[] { "Не удалось скачать драйвер. Проверь интернет.", "Could not download the driver. Check the internet connection.", "Не вдалося завантажити драйвер. Перевір інтернет." } },
            { "tNoReading",  new[] { "Этот процессор не отдал температуру.", "This processor did not give its temperature.", "Цей процесор не віддав температуру." } },
            { "tFailed",     new[] { "Не получилось включить.", "Could not turn it on.", "Не вдалося ввімкнути." } },
            { "tNothingLeft", new[] { "Ничего лишнего на компьютере не осталось.", "Nothing was left on the computer.", "Нічого зайвого на комп'ютері не залишилося." } },
            { "tOn",         new[] { "Включить температуру процессора", "Turn on the processor temperature", "Увімкнути температуру процесора" } },
            { "tOff",        new[] { "Выключить своё чтение температуры", "Turn off own temperature reading", "Вимкнути власне читання температури" } },
            { "canTurnOn",   new[] { "Температуру процессора виджет может читать сам, её нужно один раз включить.", "The widget can read the processor temperature itself, it has to be turned on once.", "Температуру процесора віджет може читати сам, її треба один раз увімкнути." } },

            // Notifications
            { "cpuAlert",    new[] { "Процессор перегрет: {0}", "Processor is overheating: {0}", "Процесор перегрітий: {0}" } },
            { "cpuAdvice",   new[] { "Он близок к пределу и начнёт сбрасывать частоты. Закрой тяжёлые программы и проверь кулер.",
                                     "It is close to its limit and will slow down. Close heavy programs and check the cooler.",
                                     "Він близький до межі й почне скидати частоти. Закрий важкі програми та перевір кулер." } },
            { "gpuAlert",    new[] { "Видеокарта перегрета: {0}", "Graphics card is overheating: {0}", "Відеокарта перегріта: {0}" } },
            { "gpuAdvice",   new[] { "Снизь настройки графики, проверь вентиляторы и обдув корпуса.",
                                     "Lower the graphics settings and check the fans and case airflow.",
                                     "Знизь налаштування графіки, перевір вентилятори та обдув корпусу." } },
            { "psuAdvice",   new[] { "Нагрузка не меньше {0}% от его мощности. Снизь её, иначе компьютер может выключиться.",
                                     "The load is at least {0}% of its rating. Lower it, or the computer may switch off.",
                                     "Навантаження не менше {0}% від його потужності. Знизь його, інакше комп'ютер може вимкнутися." } },
            { "ramAlert",    new[] { "Память почти заполнена", "Memory is almost full", "Пам'ять майже заповнена" } },
            { "ramAdvice",   new[] { "Занято {0}. Закрой лишние вкладки и программы.",
                                     "{0} in use. Close tabs and programs you do not need.",
                                     "Зайнято {0}. Закрий зайві вкладки та програми." } },

            // Tray menu
            { "mShow",       new[] { "Показывать виджет", "Show widget", "Показувати віджет" } },
            { "mPin",        new[] { "Закрепить поверх всех окон", "Keep on top of all windows", "Закріпити поверх усіх вікон" } },
            { "mCompact",    new[] { "Компактный вид", "Compact view", "Компактний вигляд" } },
            { "mThrough",    new[] { "Пропускать клики сквозь виджет", "Let clicks pass through", "Пропускати кліки крізь віджет" } },
            { "mSettings",   new[] { "Настройки", "Settings", "Налаштування" } },
            { "mAuto",       new[] { "Запускать вместе с Windows", "Start with Windows", "Запускати разом із Windows" } },
            { "mExit",       new[] { "Выход", "Exit", "Вихід" } },
            { "autoError",   new[] { "Не удалось изменить автозапуск: {0}", "Could not change autostart: {0}", "Не вдалося змінити автозапуск: {0}" } },

            // Settings window
            { "sShow",       new[] { "Что показывать", "What to show", "Що показувати" } },
            { "sWall",         new[] { "Ватты процессора и видеокарты", "Processor and graphics card watts", "Вати процесора й відеокарти" } },
            { "sChart",      new[] { "График за минуту", "One-minute chart", "Графік за хвилину" } },
            { "sPsu",        new[] { "Нагрузка на блок питания", "Power supply load", "Навантаження на блок живлення" } },
            { "sCpu",        new[] { "Процессор", "Processor", "Процесор" } },
            { "sGpu",        new[] { "Видеокарта", "Graphics card", "Відеокарта" } },
            { "sRam",        new[] { "Оперативная память", "Memory", "Оперативна пам'ять" } },
            { "sLook",       new[] { "Вид", "Look", "Вигляд" } },
            { "sLanguage",   new[] { "Язык", "Language", "Мова" } },
            { "sTheme",      new[] { "Тема", "Theme", "Тема" } },
            { "sDark",       new[] { "Тёмная", "Dark", "Темна" } },
            { "sLight",      new[] { "Светлая", "Light", "Світла" } },
            { "sAuto",       new[] { "Как в Windows", "Match Windows", "Як у Windows" } },
            { "sOpacity",    new[] { "Непрозрачность виджета", "Widget opacity", "Непрозорість віджета" } },
            { "sColor",      new[] { "Непрозрачность цвета", "Color opacity", "Непрозорість кольору" } },
            { "sBlur",       new[] { "Размытие фона", "Background blur", "Розмиття фону" } },
            { "blurNeeds",   new[] { "когда виджет прозрачный", "when the widget is see-through", "коли віджет прозорий" } },
            { "sAlerts",     new[] { "Предупреждения", "Alerts", "Попередження" } },
            { "sNotify",     new[] { "Уведомления Windows", "Windows notifications", "Сповіщення Windows" } },
            { "sBanner",     new[] { "Красная плашка на экране", "Red banner on screen", "Червона плашка на екрані" } },
            { "sSound",      new[] { "Звук тревоги", "Alarm sound", "Звук тривоги" } },
            { "gotIt",       new[] { "Понятно", "Got it", "Зрозуміло" } },
            { "sPreview",    new[] { "Показать пример тревоги", "Show an example alert", "Показати приклад тривоги" } },
            { "exampleTitle", new[] { "Так выглядит тревога", "This is what an alert looks like", "Такий вигляд має тривога" } },
            { "exampleText", new[] { "Это пример, с компьютером всё хорошо.", "This is only an example. Your computer is fine.", "Це лише приклад. З комп'ютером усе гаразд." } },
            { "sPower",      new[] { "Блок питания", "Power supply", "Блок живлення" } },
            { "sComputer",   new[] { "Твой компьютер", "Your computer", "Твій комп'ютер" } },
            { "alarmFrom",   new[] { "тревога с {0}°", "alarm at {0}°", "тривога з {0}°" } },
            { "normalTo",    new[] { "норма до {0}°", "normal up to {0}°", "норма до {0}°" } },
            { "builtIn",     new[] { "встроена в процессор", "built into the processor", "вбудована в процесор" } },
            { "setRating",   new[] { "Указать мощность", "Set the rating", "Вказати потужність" } },
            { "psuAuto",     new[] { "Авто", "Auto", "Авто" } },
            { "psuRating",   new[] { "{0} Вт", "{0} W", "{0} Вт" } },
            { "psuUnknown",  new[] { "мощность неизвестна", "rating unknown", "потужність невідома" } },
            { "psuPick",     new[] { "Обычный блок питания ничего не сообщает компьютеру. Выбери мощность с его наклейки, и виджет покажет нагрузку в процентах.",
                                     "An ordinary power supply tells the computer nothing. Pick the rating from its label, and the widget will show the load in percent.",
                                     "Звичайний блок живлення нічого не повідомляє комп'ютеру. Вибери потужність з його наклейки, і віджет покаже навантаження у відсотках." } },
            { "psuPicked",   new[] { "Мощность блока питания указана вручную.", "The power supply rating was set by hand.", "Потужність блока живлення вказано вручну." } },
            { "psuBoard",    new[] { "Мощность блока питания записана в материнской плате.", "The power supply rating comes from the motherboard.", "Потужність блока живлення записана в материнській платі." } },
            { "needSensor",  new[] { "Температура процессора появится, если запустить MSI Afterburner, Core Temp или HWiNFO.", "The processor temperature appears when MSI Afterburner, Core Temp or HWiNFO is running.", "Температура процесора з'явиться, якщо запустити MSI Afterburner, Core Temp або HWiNFO." } },
            { "sVersion",    new[] { "Версия {0}", "Version {0}", "Версія {0}" } },
            { "sTellNew",    new[] { "Сообщать о новых версиях", "Tell me about new versions", "Повідомляти про нові версії" } },
            { "newVersion",  new[] { "Вышла версия {0}", "Version {0} is out", "Вийшла версія {0}" } },
            { "update",      new[] { "Обновить", "Update", "Оновити" } },
            { "updateTo",    new[] { "Обновить до {0}", "Update to {0}", "Оновити до {0}" } },
            { "loading",     new[] { "Скачиваю {0}: {1}%", "Downloading {0}: {1}%", "Завантажую {0}: {1}%" } },
            { "installing",  new[] { "Устанавливаю {0}", "Installing {0}", "Встановлюю {0}" } },
            { "updateFail",  new[] { "Не удалось обновить", "Could not update", "Не вдалося оновити" } },
            { "openSite",    new[] { "Сайт", "Website", "Сайт" } },
            { "sUpdates",    new[] { "Новые версии на GitHub", "New versions on GitHub", "Нові версії на GitHub" } },
            { "sReport",     new[] { "Скопировать данные для отчёта", "Copy details for a bug report", "Скопіювати дані для звіту" } },
            { "sCopied",     new[] { "Скопировано", "Copied", "Скопійовано" } },

            // Installing and removing
            { "wAbout",      new[] { "Показывает нагрузку, температуры и сколько ватт берут процессор и видеокарта.", "Shows load, temperatures and how many watts the processor and graphics card draw.", "Показує навантаження, температури та скільки ватів беруть процесор і відеокарта." } },
            { "wHow",        new[] { "Установится только для тебя, без прав администратора. Удалить можно в Параметрах Windows, в списке приложений.", "Installs just for you, without administrator rights. You can remove it in Windows Settings, in the list of apps.", "Встановиться лише для тебе, без прав адміністратора. Видалити можна в Параметрах Windows, у списку програм." } },
            { "wInstall",    new[] { "Установить", "Install", "Встановити" } },
            { "wRun",        new[] { "Запустить без установки", "Run without installing", "Запустити без встановлення" } },
            { "removed",     new[] { "Watt Widget удалён.", "Watt Widget has been removed.", "Watt Widget видалено." } },
            { "setupError",  new[] { "Не получилось: {0}", "That did not work: {0}", "Не вийшло: {0}" } },
            { "stillRuns",   new[] { "Watt Widget ещё работает. Закрой его через значок возле часов и попробуй снова.", "Watt Widget is still running. Close it from its icon near the clock and try again.", "Watt Widget ще працює. Закрий його через значок біля годинника та спробуй знову." } },
            { "sClose",      new[] { "Закрыть", "Close", "Закрити" } }
        };
    }
}
