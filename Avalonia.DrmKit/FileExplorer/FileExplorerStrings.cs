using System.Globalization;

namespace Avalonia.DrmKit.FileExplorer;

/// <summary>Texts of the explorer. Russian and English are built in; an app may change any of them.</summary>
public sealed class FileExplorerStrings
{
#pragma warning disable CS1591 // The names say it all.
    public CultureInfo Culture { get; init; } = CultureInfo.CurrentUICulture;
    public string QuickAccess { get; init; } = "Quick access";
    public string Drives { get; init; } = "Drives";
    public string Disk { get; init; } = "Disk";
    public string FlashDrive { get; init; } = "Flash drive";
    public string Eject { get; init; } = "Eject";
    public string Ejected { get; init; } = "The flash drive can be removed";
    public string EjectFailed { get; init; } = "The flash drive could not be ejected";
    public string EjectBusy { get; init; } = "Wait until copying ends";
    public string Search { get; init; } = "Search in folder";
    public string NewFolder { get; init; } = "Folder";
    public string NewFolderTitle { get; init; } = "New folder";
    public string Create { get; init; } = "Create";
    public string Open { get; init; } = "Open";
    public string Cut { get; init; } = "Cut";
    public string Copy { get; init; } = "Copy";
    public string Paste { get; init; } = "Paste";
    public string Rename { get; init; } = "Rename";
    public string Delete { get; init; } = "Delete";
    public string Properties { get; init; } = "Properties";
    public string SelectAll { get; init; } = "Select all";
    public string ClearSelection { get; init; } = "Clear selection";
    public string Refresh { get; init; } = "Refresh";
    public string Back { get; init; } = "Back";
    public string Forward { get; init; } = "Forward";
    public string Up { get; init; } = "Up";
    public string Close { get; init; } = "Close";
    public string Cancel { get; init; } = "Cancel";
    public string Ok { get; init; } = "OK";
    public string Table { get; init; } = "Table";
    public string Tiles { get; init; } = "Tiles";
    public string TwoPanes { get; init; } = "Two panes";
    public string ByName { get; init; } = "By name";
    public string ByModified { get; init; } = "By date";
    public string ByType { get; init; } = "By type";
    public string BySize { get; init; } = "By size";
    public string Name { get; init; } = "Name";
    public string Modified { get; init; } = "Modified";
    public string Type { get; init; } = "Type";
    public string Size { get; init; } = "Size";
    public string Place { get; init; } = "Location";
    public string Contains { get; init; } = "Contains";
    public string Free { get; init; } = "{0} free of {1}";
    public string Items { get; init; } = "Items: {0}";
    public string Selected { get; init; } = "Selected {0}";
    public string FilesCount { get; init; } = "Files: {0}, folders: {1}";
    public string EmptyFolder { get; init; } = "The folder is empty";
    public string NothingFound { get; init; } = "Nothing found";
    public string NoPlaces { get; init; } = "There is nothing to show";
    public string CannotOpen { get; init; } = "The folder cannot be opened";
    public string TypeFolder { get; init; } = "Folder";
    public string TypeFile { get; init; } = "File";
    public string TypeFileOf { get; init; } = "{0} file";
    public string TypeTable { get; init; } = "{0} table";
    public string TypeImage { get; init; } = "{0} image";
    public string TypeText { get; init; } = "{0} text";
    public string TypeDocument { get; init; } = "{0} document";
    public string TypeArchive { get; init; } = "{0} archive";
    public string NoPreview { get; init; } = "No preview for this file";
    public string Copying { get; init; } = "Copying to “{0}”";
    public string Moving { get; init; } = "Moving to “{0}”";
    public string Deleting { get; init; } = "Deleting";
    public string Preparing { get; init; } = "Preparing";
    public string ProgressOf { get; init; } = "{0}, {1} of {2}";
    public string SecondsLeft { get; init; } = "{0} s left";
    public string MinutesLeft { get; init; } = "{0} min left";
    public string Copied { get; init; } = "Copied: {0}";
    public string Moved { get; init; } = "Moved: {0}";
    public string Deleted { get; init; } = "Deleted: {0}";
    public string Stopped { get; init; } = "Stopped. Done: {0}";
    public string SkippedMore { get; init; } = "skipped: {0}";
    public string NotAll { get; init; } = "Not everything was done";
    public string AndMore { get; init; } = "and {0} more";
    public string DeleteOne { get; init; } = "Delete “{0}”?";
    public string DeleteMany { get; init; } = "Delete the selected items ({0})?";
    public string DeleteForever { get; init; } = "They cannot be restored.";
    public string ConflictTitle { get; init; } = "“{0}” is already there";
    public string ConflictNew { get; init; } = "New: {0}, {1}";
    public string ConflictOld { get; init; } = "There: {0}, {1}";
    public string ConflictForAll { get; init; } = "Do the same for the rest";
    public string Replace { get; init; } = "Replace";
    public string Skip { get; init; } = "Skip";
    public string KeepBoth { get; init; } = "Keep both";
    public string CloseBusy { get; init; } = "Copying is not finished";
    public string CloseBusyText { get; init; } = "If you close now, it will stop.";
    public string KeepWaiting { get; init; } = "Keep copying";
    public string StopAndClose { get; init; } = "Stop and close";
    public string Choose { get; init; } = "Choose";
    public string ChooseFile { get; init; } = "Choose a file";
    public string ChooseFiles { get; init; } = "Choose files";
    public string ChooseFolder { get; init; } = "Choose a folder";
    public string NameEmpty { get; init; } = "Enter a name";
    public string NameBadChars { get; init; } = "These characters are not allowed: \\ / : * ? \" < > |";
    public string NameTooLong { get; init; } = "The name is too long";
    public string NameTaken { get; init; } = "This name is already taken";
    public string NameReserved { get; init; } = "This name is not allowed";
    public string ErrorNoAccess { get; init; } = "no permission";
    public string ErrorNoSpace { get; init; } = "not enough space";
    public string ErrorNeedSpace { get; init; } = "Not enough space: {0} more is needed";
    public string ErrorReadOnly { get; init; } = "the disk is write-protected";
    public string ErrorTooLarge { get; init; } = "the file is too large for this flash drive";
    public string ErrorIntoItself { get; init; } = "a folder cannot be placed into itself";
    public string ErrorMissing { get; init; } = "not found, it may have been removed";
    public string ErrorLink { get; init; } = "this is a link, it is not copied";
    public string ErrorFolderAndFile { get; init; } = "a file and a folder have the same name";
    public string[] SizeUnits { get; init; } = { "B", "KB", "MB", "GB", "TB" };
#pragma warning restore CS1591

    /// <summary>English texts.</summary>
    public static FileExplorerStrings English { get; } = new() { Culture = CultureInfo.GetCultureInfo("en-GB") };

    /// <summary>Russian texts.</summary>
    public static FileExplorerStrings Russian { get; } = new()
    {
        Culture = CultureInfo.GetCultureInfo("ru-RU"),
        QuickAccess = "Быстрый доступ", Drives = "Диски", Disk = "Диск", FlashDrive = "Флэшка", Eject = "Извлечь",
        Ejected = "Флэшку можно вынимать", EjectFailed = "Не удалось извлечь флэшку", EjectBusy = "Подождите, пока закончится копирование",
        Search = "Поиск в папке", NewFolder = "Папка", NewFolderTitle = "Новая папка", Create = "Создать", Open = "Открыть",
        Cut = "Вырезать", Copy = "Копировать", Paste = "Вставить", Rename = "Переименовать", Delete = "Удалить", Properties = "Свойства",
        SelectAll = "Выбрать всё", ClearSelection = "Снять выбор", Refresh = "Обновить", Back = "Назад", Forward = "Вперёд", Up = "Вверх",
        Close = "Закрыть", Cancel = "Отмена", Ok = "Понятно", Table = "Таблица", Tiles = "Плитка", TwoPanes = "Две панели",
        ByName = "По имени", ByModified = "По дате", ByType = "По типу", BySize = "По размеру",
        Name = "Имя", Modified = "Изменён", Type = "Тип", Size = "Размер", Place = "Где лежит", Contains = "Внутри",
        Free = "Свободно {0} из {1}", Items = "Элементов: {0}", Selected = "Выбрано {0}", FilesCount = "файлов: {0}, папок: {1}",
        EmptyFolder = "Папка пуста", NothingFound = "Ничего не найдено", NoPlaces = "Показывать нечего", CannotOpen = "Папка не открывается",
        TypeFolder = "Папка", TypeFile = "Файл", TypeFileOf = "Файл {0}", TypeTable = "Таблица {0}", TypeImage = "Рисунок {0}",
        TypeText = "Текст {0}", TypeDocument = "Документ {0}", TypeArchive = "Архив {0}", NoPreview = "Для этого файла просмотра нет",
        Copying = "Копирование: «{0}»", Moving = "Перенос: «{0}»", Deleting = "Удаление", Preparing = "Подготовка",
        ProgressOf = "{0}, {1} из {2}", SecondsLeft = "осталось {0} с", MinutesLeft = "осталось {0} мин",
        Copied = "Скопировано: {0}", Moved = "Перенесено: {0}", Deleted = "Удалено: {0}", Stopped = "Прервано. Готово: {0}",
        SkippedMore = "пропущено: {0}", NotAll = "Получилось не всё", AndMore = "и ещё {0}",
        DeleteOne = "Удалить «{0}»?", DeleteMany = "Удалить выбранное ({0})?", DeleteForever = "Восстановить будет нельзя.",
        ConflictTitle = "«{0}» здесь уже есть", ConflictNew = "Новый: {0}, {1}", ConflictOld = "Здесь: {0}, {1}",
        ConflictForAll = "Так же поступить с остальными", Replace = "Заменить", Skip = "Пропустить", KeepBoth = "Оставить оба",
        CloseBusy = "Копирование ещё идёт", CloseBusyText = "Если закрыть сейчас, оно прервётся.", KeepWaiting = "Продолжить копирование",
        StopAndClose = "Прервать и закрыть", Choose = "Выбрать", ChooseFile = "Выберите файл", ChooseFiles = "Выберите файлы",
        ChooseFolder = "Выберите папку", NameEmpty = "Введите имя", NameBadChars = "Нельзя использовать знаки \\ / : * ? \" < > |",
        NameTooLong = "Имя слишком длинное", NameTaken = "Такое имя уже есть", NameReserved = "Такое имя использовать нельзя",
        ErrorNoAccess = "нет прав", ErrorNoSpace = "не хватает места", ErrorNeedSpace = "Не хватает места: нужно ещё {0}",
        ErrorReadOnly = "диск защищён от записи", ErrorTooLarge = "файл слишком большой для этой флэшки",
        ErrorIntoItself = "папку нельзя положить в неё саму", ErrorMissing = "не найдено, возможно, уже удалено",
        ErrorLink = "это ссылка, она не копируется", ErrorFolderAndFile = "файл и папка называются одинаково",
        SizeUnits = new[] { "Б", "КБ", "МБ", "ГБ", "ТБ" },
    };

    /// <summary>Russian or English by the culture.</summary>
    public static FileExplorerStrings For(CultureInfo culture) => culture.TwoLetterISOLanguageName == "ru" ? Russian : English;

    internal string F(string format, params object[] args) => string.Format(Culture, format, args);

    internal string FormatSize(long bytes)
    {
        double value = bytes;
        var unit = 0;
        // 1023.6 KB would be written as «1024 KB».
        while (Math.Round(value) >= 1024 && unit < SizeUnits.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        return $"{value.ToString(unit > 0 && Math.Round(value, 1) < 10 ? "0.#" : "0", Culture)} {SizeUnits[unit]}";
    }

    internal string FormatDate(DateTime time) => time.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture);

    internal string TypeOf(string path, bool isFolder)
    {
        if (isFolder)
            return TypeFolder;
        var ext = Path.GetExtension(path).TrimStart('.').ToUpperInvariant();
        return ext.Length == 0 ? TypeFile : F(FileKinds.Of(path) switch
        {
            FileKind.Table => TypeTable,
            FileKind.Image => TypeImage,
            FileKind.Text => TypeText,
            FileKind.Document => TypeDocument,
            FileKind.Archive => TypeArchive,
            _ => TypeFileOf,
        }, ext);
    }

    internal string Explain(FileError error) => error.Problem switch
    {
        FileProblem.NoAccess => ErrorNoAccess,
        FileProblem.NoSpace => ErrorNoSpace,
        FileProblem.ReadOnlyDisk => ErrorReadOnly,
        FileProblem.TooLargeForDisk => ErrorTooLarge,
        FileProblem.IntoItself => ErrorIntoItself,
        FileProblem.Missing => ErrorMissing,
        FileProblem.Link => ErrorLink,
        FileProblem.FolderAndFile => ErrorFolderAndFile,
        _ => error.Details,
    };
}
