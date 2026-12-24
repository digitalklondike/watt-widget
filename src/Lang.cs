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
            { "wall",        new[] { "Из розетки, расчёт", "From the wall, estimated", "З розетки, розрахунок" } },
            { "wallRough",   new[] { "Из розетки, примерно", "From the wall, roughly", "З розетки, приблизно" } },
            { "battery",     new[] { "От батареи", "From the battery", "Від батареї" } },
            { "psuShort",    new[] { "Блок питания {0}", "Power supply {0}", "Блок живлення {0}" } },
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
            { "tip",         new[] { "Из розетки", "Wall", "З розетки" } },

            // Notifications
            { "cpuAlert",    new[] { "Процессор перегрет: {0}", "Processor is overheating: {0}", "Процесор перегрітий: {0}" } },
            { "cpuAdvice",   new[] { "Он близок к пределу и начнёт сбрасывать частоты. Закрой тяжёлые программы и проверь кулер.",
                                     "It is close to its limit and will slow down. Close heavy programs and check the cooler.",
                                     "Він близький до межі й почне скидати частоти. Закрий важкі програми та перевір кулер." } },
            { "gpuAlert",    new[] { "Видеокарта перегрета: {0}", "Graphics card is overheating: {0}", "Відеокарта перегріта: {0}" } },
            { "gpuAdvice",   new[] { "Снизь настройки графики, проверь вентиляторы и обдув корпуса.",
                                     "Lower the graphics settings and check the fans and case airflow.",
                                     "Знизь налаштування графіки, перевір вентилятори та обдув корпусу." } },
            { "psuAdvice",   new[] { "По расчёту нагрузка {0}% от номинала. Снизь её, иначе компьютер может выключиться.",
                                     "Estimated load is {0}% of the rating. Lower it, or the computer may switch off.",
                                     "За розрахунком навантаження {0}% від номіналу. Знизь його, інакше комп'ютер може вимкнутися." } },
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
            { "sWall",       new[] { "Потребление из розетки", "Wall power", "Споживання з розетки" } },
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
            { "psuRating",   new[] { "{0} Вт", "{0} W", "{0} Вт" } },
            { "psuAbout",    new[] { "около {0} Вт", "about {0} W", "близько {0} Вт" } },
            { "psuFromSaved", new[] { "Блок питания не передаёт данные, поэтому взято сохранённое значение.", "The power supply sends no data, so the saved value is used.", "Блок живлення не передає дані, тому взято збережене значення." } },
            { "psuFromParts", new[] { "Блок питания не передаёт данные. Его мощность оценена по видеокарте и процессору и уточняется сама.", "The power supply sends no data. Its rating is estimated from the graphics card and processor and corrects itself.", "Блок живлення не передає дані. Його потужність оцінено за відеокартою та процесором і уточнюється сама." } },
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
            { "wAbout",      new[] { "Показывает нагрузку, температуры и сколько ватт компьютер берёт из розетки.", "Shows load, temperatures and how many watts your computer draws from the wall.", "Показує навантаження, температури й скільки ватів комп'ютер бере з розетки." } },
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
