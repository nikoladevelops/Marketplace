using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;

namespace Marketplace.Api.Infrastructure.Localization;

// The API writes its messages in English, right where they belong in the code. When the browser asks
// for Bulgarian (Accept-Language: bg, sent by the web app), they are translated on the way out:
//   - every error response, through AddProblemDetails (see Program.cs)
//   - the few texts in normal responses, through http.Translate("...")
// A message without a translation stays English, so a missing entry is never an error.
public static partial class Translations
{
    // Messages that contain values use {0}, {1} ...: "You can have at most {0} ads." kept as they are.
    // {field} is a field name ("The {field} field is required."), translated with FieldNames below.
    internal static readonly Dictionary<string, string> Bulgarian = new()
    {
        // ---- accounts and sessions
        ["This account has been suspended."] = "Този профил е спрян.",
        ["This account no longer exists."] = "Този профил вече не съществува.",
        ["Your session has expired. Please sign in again."] = "Сесията ви изтече. Моля, влезте отново.",
        ["Wrong user name or password."] = "Грешно потребителско име или парола.",
        ["Please complete the security check and try again."] = "Моля, изчакайте проверката за сигурност и опитайте отново.",
        ["Use letters and digits, with '_', '-' or '.' only between them."] = "Използвайте букви и цифри; „_“, „-“ и „.“ само между тях.",
        ["This user name is reserved. Please choose another one."] = "Това потребителско име е запазено. Моля, изберете друго.",
        ["Enter a valid email address."] = "Въведете валиден имейл адрес.",
        ["Password reset by email is not set up on this site. Please ask an administrator to set a new password."] =
            "Възстановяването на парола по имейл не е настроено на този сайт. Помолете администратор да ви зададе нова парола.",
        ["This link is invalid or has expired. Please ask for a new one."] = "Тази връзка е невалидна или е изтекла. Моля, поискайте нова.",
        ["You cannot do this to your own account."] = "Не можете да направите това със собствения си профил.",
        ["Administrators can only be changed from the server command line (dotnet run -- user:remove-role)."] =
            "Администраторите се променят само от командния ред на сървъра (dotnet run -- user:remove-role).",
        ["No such user."] = "Няма такъв потребител.",
        ["This user is no longer available."] = "Този потребител вече не е достъпен.",
        ["This user does not share contact details with you."] = "Този потребител не споделя данните си за контакт с вас.",

        // ---- ads
        ["This ad does not exist."] = "Тази обява не съществува.",
        ["This ad does not exist or was removed."] = "Тази обява не съществува или е премахната.",
        ["You can only edit your own ads."] = "Можете да редактирате само своите обяви.",
        ["You can only delete your own ads."] = "Можете да изтривате само своите обяви.",
        ["A chat about this ad was reported and is waiting for a moderator. You can delete the ad once it was reviewed."] =
            "Чат за тази обява е докладван и чака модератор. Ще можете да изтриете обявата, след като бъде прегледан.",
        ["You can have at most {0} ads. Delete one or upgrade to Premium."] = "Можете да имате най-много {0} обяви. Изтрийте някоя или преминете към Премиум.",
        ["The title needs at least {0} visible characters."] = "Заглавието трябва да има поне {0} видими знака.",
        ["The description needs at least {0} visible characters."] = "Описанието трябва да има поне {0} видими знака.",
        ["The location needs at least {0} visible characters."] = "Местоположението трябва да има поне {0} видими знака.",
        ["Links are not allowed in ads. Buyers can contact you through the chat."] = "В обявите не се допускат връзки. Купувачите могат да ви пишат в чата.",
        ["Send both latitude and longitude, or neither."] = "Изпратете и географска ширина, и дължина, или нито една от двете.",
        ["Select a category."] = "Изберете категория.",
        ["Select a valid category."] = "Изберете съществуваща категория.",
        ["Add at least one image."] = "Добавете поне една снимка.",
        ["At most 4 images."] = "Най-много 4 снимки.",
        ["The same image is listed twice."] = "Една и съща снимка е добавена два пъти.",
        ["One or more images do not exist, belong to someone else or are used by another ad. Upload them again."] =
            "Някои снимки не съществуват, са на друг потребител или са в друга обява. Качете ги отново.",

        // ---- photos
        ["The file is empty."] = "Файлът е празен.",
        ["Images can be at most 5 MB."] = "Снимките могат да са най-много 5 MB.",
        ["Only JPEG, PNG and WebP images are allowed."] = "Разрешени са само снимки във формат JPEG, PNG и WebP.",
        ["The image could not be read. It may be damaged."] = "Снимката не може да бъде прочетена. Може да е повредена.",
        ["This image is too large. Please use a photo of at most 50 megapixels."] = "Снимката е твърде голяма. Използвайте снимка до 50 мегапиксела.",
        ["This image is too large. Please use a smaller photo."] = "Снимката е твърде голяма. Използвайте по-малка снимка.",
        ["Too many unused uploads. Finish or cancel the ad you are creating first."] = "Имате твърде много неизползвани снимки. Първо завършете или откажете обявата, която създавате.",
        ["Send 1 to {0} images."] = "Изпратете от 1 до {0} снимки.",

        // ---- AI
        ["AI suggestions are not configured on this server."] = "Предложенията с ИИ не са настроени на този сървър.",
        ["AI suggestions are not available right now. Please fill in the details yourself."] = "Предложенията с ИИ не са достъпни в момента. Моля, попълнете данните сами.",
        ["Many people are using AI suggestions right now. Please try again in a minute."] = "В момента много хора използват предложенията с ИИ. Опитайте отново след минута.",
        ["We could not see an item for sale in this photo. Try a photo of the item itself."] = "Не открихме предмет за продажба на снимката. Опитайте със снимка на самия предмет.",
        ["We could not describe this photo. Try a clearer picture or fill in the details yourself."] = "Не успяхме да опишем снимката. Опитайте с по-ясна снимка или попълнете данните сами.",

        // ---- profiles
        ["Add a phone number to show it."] = "Добавете телефонен номер, за да го покажете.",
        ["Use 8 to 15 digits, without spaces or symbols."] = "Използвайте от 8 до 15 цифри, без интервали и символи.",
        ["Links are not allowed in profiles."] = "В профила не се допускат връзки.",
        ["Someone reported a chat with you and a moderator has not reviewed it yet. You can delete the account after that."] =
            "Някой е докладвал чат с вас и модератор още не го е прегледал. Ще можете да изтриете профила след това.",
        ["Add a valid phone number to your profile first."] = "Първо добавете валиден телефонен номер в профила си.",

        // ---- chat
        ["Messages must be 1 to {0} characters."] = "Съобщенията трябва да са от 1 до {0} знака.",
        ["You cannot message yourself."] = "Не можете да пишете на себе си.",
        ["Chats are only possible between an ad's owner and an interested buyer."] = "Чатът е възможен само между собственика на обявата и купувач.",
        ["You can reply once this person has written to you about your ad."] = "Ще можете да отговорите, след като този човек ви пише за обявата.",
        ["You blocked this user. Unblock them to send messages."] = "Блокирали сте този потребител. Отблокирайте го, за да му пишете.",
        ["You cannot send messages to this user."] = "Не можете да изпращате съобщения на този потребител.",
        ["You have started many new conversations today. Please try again tomorrow."] = "Днес започнахте много нови разговори. Опитайте отново утре.",
        ["You cannot block yourself."] = "Не можете да блокирате себе си.",
        ["Administrators cannot be blocked."] = "Администраторите не могат да бъдат блокирани.",
        ["Administrators cannot be reported."] = "Администраторите не могат да бъдат докладвани.",
        ["Pick a valid reason."] = "Изберете причина от списъка.",
        ["Describe what happened in at least {0} characters."] = "Опишете какво се случи с поне {0} знака.",
        ["There is nothing to report: this person has not written to you."] = "Няма какво да докладвате: този човек не ви е писал.",
        ["You already reported this chat."] = "Вече докладвахте този разговор.",
        ["📞 My phone number: {0}"] = "📞 Моят телефон: {0}",

        // ---- two requests at the same moment (ConflictExceptionHandler)
        ["Someone changed this at the same moment. Please reload the page and try again."] = "Някой промени това в същия момент. Презаредете страницата и опитайте отново.",

        // ---- admin
        ["No such report."] = "Няма такъв сигнал.",
        ["This report was already resolved."] = "Този сигнал вече е разгледан.",
        ["{0} is already banned."] = "{0} вече е спрян.",
        ["{0} is not banned."] = "{0} не е спрян.",
        ["Unknown role. Use one of: {0}."] = "Непозната роля. Използвайте една от: {0}.",

        // ---- built-in validation and account messages (ASP.NET Core, Identity)
        ["One or more validation errors occurred."] = "Някои полета са попълнени неправилно.",
        ["The {field} field is required."] = "Полето „{field}“ е задължително.",
        ["The field {field} must be a string with a minimum length of {0} and a maximum length of {1}."] = "Полето „{field}“ трябва да е от {0} до {1} знака.",
        ["The field {field} must be a string with a maximum length of {0}."] = "Полето „{field}“ може да е най-много {0} знака.",
        ["The field {field} must be between {0} and {1}."] = "Полето „{field}“ трябва да е между {0} и {1}.",
        ["The {field} field is not a valid e-mail address."] = "Полето „{field}“ не е валиден имейл адрес.",
        ["Username '{0}' is already taken."] = "Потребителското име „{0}“ е заето.",
        ["Email '{0}' is already taken."] = "Имейлът „{0}“ вече е регистриран.",
        ["Email '{0}' is invalid."] = "Имейлът „{0}“ не е валиден.",
        ["Username '{0}' is invalid, can only contain letters or digits."] = "Потребителското име „{0}“ не е валидно: използвайте букви, цифри, „_“, „-“ или „.“.",
        ["Passwords must be at least {0} characters."] = "Паролата трябва да е поне {0} знака.",
        ["Passwords must have at least one non alphanumeric character."] = "Паролата трябва да съдържа поне един символ (например !, # или ?).",
        ["Passwords must have at least one digit ('0'-'9')."] = "Паролата трябва да съдържа поне една цифра.",
        ["Passwords must have at least one lowercase ('a'-'z')."] = "Паролата трябва да съдържа поне една малка латинска буква.",
        ["Passwords must have at least one uppercase ('A'-'Z')."] = "Паролата трябва да съдържа поне една главна латинска буква.",
        ["Incorrect password."] = "Грешна парола.",
        ["The new password must be different from the current one."] = "Новата парола трябва да е различна от текущата.",
        ["The password is wrong."] = "Паролата е грешна.",
        ["The request could not be read. Check the values and try again."] = "Заявката не може да бъде прочетена. Проверете стойностите и опитайте отново.",
        ["You can save up to {0} ads. Remove some first."] = "Можете да запазите до {0} обяви. Първо премахнете някои.",
        ["This text is too long: at most {0} characters."] = "Текстът е твърде дълъг: най-много {0} знака.",
        ["Unsuspend this account before making it an admin."] = "Първо възстановете този профил, после го направете администратор.",
        ["Too many requests. Please wait a moment and try again."] = "Твърде много заявки. Изчакайте малко и опитайте отново.",

        // ---- standard titles of error responses that have no detail of their own
        ["Bad Request"] = "Невалидна заявка",
        ["Unauthorized"] = "Не сте влезли в профила си",
        ["Forbidden"] = "Нямате достъп",
        ["Not Found"] = "Не е намерено",
        ["Method Not Allowed"] = "Действието не е позволено",
        ["Conflict"] = "Конфликт",
        ["Content Too Large"] = "Файлът или заявката са твърде големи",
        ["Unsupported Media Type"] = "Неподдържан формат на заявката",
        ["Unprocessable Entity"] = "Заявката не може да бъде обработена",
        ["Precondition Required"] = "Нужна е проверка за сигурност",
        ["Too Many Requests"] = "Твърде много заявки",
        ["An error occurred while processing your request."] = "Възникна грешка при обработката на заявката.",
        ["Internal Server Error"] = "Грешка в сървъра",
        ["Service Unavailable"] = "Услугата не е достъпна",

        ["An admin account cannot be deleted. Remove the admin role from the server command line first (dotnet run -- user:remove-role)."] =
            "Администраторски профил не може да се изтрие. Първо премахнете ролята от командния ред на сървъра (dotnet run -- user:remove-role).",
    };

    // The property names ASP.NET Core puts into its validation messages.
    private static readonly Dictionary<string, string> FieldNames = new()
    {
        ["Title"] = "Заглавие",
        ["Description"] = "Описание",
        ["Location"] = "Местоположение",
        ["Price"] = "Цена",
        ["Password"] = "Парола",
        ["NewPassword"] = "Нова парола",
        ["CurrentPassword"] = "Текуща парола",
        ["UserName"] = "Потребителско име",
        ["Email"] = "Имейл",
        ["Login"] = "Потребител",
        ["Body"] = "Съобщение",
        ["Reason"] = "Причина",
    };

    // The entries with placeholders turned into patterns: "You can have at most (?<v0>.+?) ads\. ..."
    private static readonly (Regex Pattern, string Bulgarian)[] Templates = Bulgarian
        .Where(entry => Placeholder().IsMatch(entry.Key))
        .Select(entry => (new Regex("^" + EscapedPlaceholder().Replace(Regex.Escape(entry.Key), "(?<v$1>.+?)") + "$"), entry.Value))
        .ToArray();

    public static string Translate(string english, string language)
    {
        if (language != "bg")
        {
            return english;
        }

        if (Bulgarian.TryGetValue(english, out string? exact))
        {
            return exact;
        }

        foreach (var (pattern, bulgarian) in Templates)
        {
            Match match = pattern.Match(english);

            if (match.Success)
            {
                return Placeholder().Replace(bulgarian, placeholder =>
                {
                    string name = placeholder.Groups[1].Value, value = match.Groups["v" + name].Value;
                    return name == "field" ? FieldNames.GetValueOrDefault(value, value) : value;
                });
            }
        }

        return english;
    }

    // "bg" when the browser prefers Bulgarian (first in Accept-Language), otherwise "en".
    public static string LanguageOf(HttpContext http)
    {
        string? preferred = http.Request.GetTypedHeaders().AcceptLanguage
            .OrderByDescending(l => l.Quality ?? 1)
            .Select(l => l.Value.Value)
            .FirstOrDefault();

        return preferred?.StartsWith("bg", StringComparison.OrdinalIgnoreCase) == true ? "bg" : "en";
    }

    public static string Translate(this HttpContext http, string english) => Translate(english, LanguageOf(http));

    // Translates an error response: its detail, title and every field message.
    public static void Apply(ProblemDetails problem, HttpContext http)
    {
        string language = LanguageOf(http);

        if (language == "en")
        {
            return;
        }

        problem.Detail = problem.Detail is null ? null : Translate(problem.Detail, language);
        problem.Title = problem.Title is null ? null : Translate(problem.Title, language);

        if (problem is HttpValidationProblemDetails validation)
        {
            foreach (string field in validation.Errors.Keys.ToList())
            {
                validation.Errors[field] = validation.Errors[field].Select(m => Translate(m, language)).ToArray();
            }
        }
    }

    [GeneratedRegex(@"\{(field|\d)\}")]
    private static partial Regex Placeholder();

    // A placeholder after Regex.Escape, which turns "{0}" into "\{0}".
    [GeneratedRegex(@"\\\{(field|\d)\}")]
    private static partial Regex EscapedPlaceholder();
}
