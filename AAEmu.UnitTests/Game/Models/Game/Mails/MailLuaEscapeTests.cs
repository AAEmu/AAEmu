using System.Reflection;
using AAEmu.Commons.Utils;
using AAEmu.Game.Core.Managers;
using AAEmu.Game.Models.Game.Mails;
using NLua;

namespace AAEmu.UnitTests.Game.Models.Game.Mails;

[NotInParallel]
public sealed class MailLuaEscapeTests
{
    private const uint ItemTemplateId = 12345;
    private const uint BuyerId = 7;

    private static readonly FieldInfo s_localeInstance = typeof(Singleton<LocalizationManager>)
        .GetField("s_instance", BindingFlags.Static | BindingFlags.NonPublic)!;
    private static readonly FieldInfo s_nameInstance = typeof(Singleton<NameManager>)
        .GetField("s_instance", BindingFlags.Static | BindingFlags.NonPublic)!;

    private object _previousLocale;
    private object _previousNames;

    [Before(Test)]
    public void Setup()
    {
        _previousLocale = s_localeInstance.GetValue(null);
        _previousNames = s_nameInstance.GetValue(null);
    }

    [After(Test)]
    public void Teardown()
    {
        s_localeInstance.SetValue(null, _previousLocale);
        s_nameInstance.SetValue(null, _previousNames);
    }

    private static object[] EvaluateBody(string mailText)
    {
        using var lua = new Lua();
        lua.State.Encoding = System.Text.Encoding.UTF8;
        lua.DoString("function body(...) return select('#', ...), ... end");
        return lua.DoString("return " + mailText);
    }

    [Test]
    [Arguments("Norrick's Burning Sword")]
    [Arguments("Huile de graine d'Arcum Iris")]
    [Arguments("Farmer's \\ 'cottage' \"north\"")]
    [Arguments("line\r\nnext\t\0" + "123")]
    [Arguments("'); injected = true; --")]
    [Arguments("DEL \u007f123")]
    [Arguments("")]
    public async Task EscapeLuaString_ValueStaysOneLiteralArgument(string name)
    {
        using var lua = new Lua();
        lua.State.Encoding = System.Text.Encoding.UTF8;
        lua.DoString("function body(...) return select('#', ...), ... end");
        var result = lua.DoString($"return body('{BaseMail.EscapeLuaString(name)}', 7, 400000)");

        await Assert.That(Convert.ToInt32(result[0])).IsEqualTo(3);
        await Assert.That((string)result[1]).IsEqualTo(name);
        await Assert.That(Convert.ToInt64(result[2])).IsEqualTo(7);
        await Assert.That(lua["injected"]).IsNull();
    }

    [Test]
    public async Task AuctionMail_ItemNameWithApostrophe_BodyStaysValidLua()
    {
        const string itemName = "Norrick's Burning Sword";

        var locale = new LocalizationManager();
        var translations = (Dictionary<string, string>)typeof(LocalizationManager)
            .GetField("_translations", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(locale)!;
        translations[$"items:name:{ItemTemplateId}"] = itemName;
        s_localeInstance.SetValue(null, locale);

        var names = new NameManager();
        names.Load([], [], []);
        names.AddCharacter(BuyerId, "buyer", 1);
        s_nameInstance.SetValue(null, names);

        var mail = new MailForAuction(ItemTemplateId, 1, 1000, 10);
        await Assert.That(mail.FinalizeForBidFail(BuyerId, 500)).IsTrue();

        var result = EvaluateBody(mail.Body.Text);
        await Assert.That(Convert.ToInt32(result[0])).IsEqualTo(1);
        await Assert.That((string)result[1]).IsEqualTo(itemName);
    }
}
