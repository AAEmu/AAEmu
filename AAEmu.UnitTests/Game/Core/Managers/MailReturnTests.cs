using System.Reflection;
using AAEmu.Commons.Utils;
using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Managers.Id;
using AAEmu.Game.Core.Managers.UnitManagers;
using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Mails;
using AAEmu.UnitTests.Utils.Mocks;

namespace AAEmu.UnitTests.Game.Core.Managers;

[NotInParallel]
public sealed class MailReturnTests
{
    private const uint AliceId = 1;
    private const uint BobId = 2;
    private const uint CarolId = 3;

    private static readonly FieldInfo s_mailInstance = InstanceField<MailManager>();
    private static readonly FieldInfo s_nameInstance = InstanceField<NameManager>();
    private static readonly FieldInfo s_worldInstance = InstanceField<WorldManager>();

    private object _previousMail;
    private object _previousName;
    private object _previousWorld;

    private NameManager _names;
    private MailManager _mailManager;
    private IWorldManager _worldForMailManager;
    private TUnit.Mocks.Mock<IWorldManager> _worldMock;

    private static FieldInfo InstanceField<T>() where T : class =>
        typeof(Singleton<T>).GetField("s_instance", BindingFlags.Static | BindingFlags.NonPublic)!;

    [Before(Test)]
    public void Setup()
    {
        _previousMail = s_mailInstance.GetValue(null);
        _previousName = s_nameInstance.GetValue(null);
        _previousWorld = s_worldInstance.GetValue(null);

        _names = new NameManager();
        _names.Load([], [], []);
        _names.AddCharacter(AliceId, "Alice", 1);
        _names.AddCharacter(BobId, "Bob", 2);
        _names.AddCharacter(CarolId, "Carol", 3);

        var mailIds = new MailIdManager();
        mailIds.Initialize();

        _worldMock = Mock.Of<IWorldManager>();
        _mailManager = new MailManager(
            mailIds,
            _names,
            Mock.Of<IItemManager>().Object,
            Mock.Of<ITaskManager>().Object,
            _worldMock.Object,
            new Lazy<IHousingManager>(() => Mock.Of<IHousingManager>().Object),
            Mock.Of<ILocalizationManager>().Object);
        _mailManager._allPlayerMails = [];

        // An empty world: nobody is online
        var world = new WorldManager(
            Mock.Of<ITickManager>().Object,
            Mock.Of<IWorldIdManager>().Object,
            new Lazy<IZoneManager>(() => Mock.Of<IZoneManager>().Object),
            new Lazy<IIndunManager>(() => Mock.Of<IIndunManager>().Object),
            new Lazy<IFamilyManager>(() => Mock.Of<IFamilyManager>().Object));

        s_mailInstance.SetValue(null, _mailManager);
        s_nameInstance.SetValue(null, _names);
        s_worldInstance.SetValue(null, world);
    }

    [After(Test)]
    public void Teardown()
    {
        s_mailInstance.SetValue(null, _previousMail);
        s_nameInstance.SetValue(null, _previousName);
        s_worldInstance.SetValue(null, _previousWorld);
    }

    private BaseMail SendPlayerMail(uint fromId, string fromName, uint toId, string toName)
    {
        var mail = new BaseMail
        {
            MailType = MailType.Normal,
            Title = "hello",
            ReceiverName = toName
        };
        mail.Header.SenderId = fromId;
        mail.Header.SenderName = fromName;
        mail.Header.ReceiverId = toId;
        mail.Header.Status = MailStatus.Unread;
        mail.Body.Text = "text";
        mail.Body.RecvDate = DateTime.UtcNow.AddMinutes(-1);
        if (!mail.Send())
            throw new InvalidOperationException("test mail was not sent");
        return mail;
    }

    private CharacterManager CreateCharacterManager() => new(
        Mock.Of<IWorldManager>().Object,
        Mock.Of<IAccountManager>().Object,
        _names,
        Mock.Of<ICharacterIdManager>().Object,
        Mock.Of<IFactionManager>().Object,
        Mock.Of<ISkillManager>().Object,
        Mock.Of<IItemManager>().Object,
        Mock.Of<IHousingManager>().Object,
        Mock.Of<IFamilyManager>().Object,
        _mailManager,
        Mock.Of<ITaskManager>().Object,
        Mock.Of<ISaveManager>().Object);

    [Test]
    public async Task ReturnToSender_SwapsSenderAndReceiver_AndKeepsOneEntry()
    {
        var mail = SendPlayerMail(BobId, "Bob", AliceId, "Alice");

        var returned = mail.ReturnToSender();

        await Assert.That(returned).IsTrue();
        await Assert.That(mail.Header.ReceiverId).IsEqualTo(BobId);
        await Assert.That(mail.ReceiverName).IsEqualTo("Bob");
        await Assert.That(mail.Header.SenderId).IsEqualTo(AliceId);
        await Assert.That(mail.Header.SenderName).IsEqualTo("Alice");
        await Assert.That(mail.Header.Returned).IsTrue();
        await Assert.That(_mailManager.AllPlayerMails.Count).IsEqualTo(1);
        await Assert.That(_mailManager.AllPlayerMails[mail.Id]).IsSameReferenceAs(mail);
    }

    [Test]
    public async Task ReturnToSender_ReturnedMail_CannotBeReturnedAgain()
    {
        var mail = SendPlayerMail(BobId, "Bob", AliceId, "Alice");
        await Assert.That(mail.ReturnToSender()).IsTrue();

        mail.IsDelivered = false;

        await Assert.That(mail.CanReturnMail()).IsFalse();
        await Assert.That(mail.ReturnToSender()).IsFalse();
        await Assert.That(mail.Header.ReceiverId).IsEqualTo(BobId);
    }

    [Test]
    public async Task ReturnToSender_SenderNoLongerExists_LeavesMailUnchanged()
    {
        var mail = SendPlayerMail(BobId, "Bob", AliceId, "Alice");
        // Bob was deleted and his name released
        _names.RemoveCharacterId(BobId);
        _names.AddCharacter(BobId, "!Bob", 2);

        var returned = mail.ReturnToSender();

        await Assert.That(returned).IsFalse();
        await Assert.That(mail.Header.ReceiverId).IsEqualTo(AliceId);
        await Assert.That(mail.ReceiverName).IsEqualTo("Alice");
        await Assert.That(mail.Header.SenderId).IsEqualTo(BobId);
        await Assert.That(mail.Header.SenderName).IsEqualTo("Bob");
        await Assert.That(mail.Header.Returned).IsFalse();
    }

    [Test]
    public async Task DeleteCharacterAssets_ReturnsOnlyMailsSentToTheDeletedCharacter()
    {
        var toAlice = SendPlayerMail(BobId, "Bob", AliceId, "Alice");
        var toCarol = SendPlayerMail(BobId, "Bob", CarolId, "Carol");
        var alice = new CharacterMock { Id = AliceId, Name = "Alice", AccountId = 1 };

        CreateCharacterManager().DeleteCharacterAssets(alice, false);

        await Assert.That(toAlice.Header.ReceiverId).IsEqualTo(BobId);
        await Assert.That(toAlice.Header.Returned).IsTrue();
        await Assert.That(toCarol.Header.ReceiverId).IsEqualTo(CarolId);
        await Assert.That(toCarol.Header.SenderId).IsEqualTo(BobId);
        await Assert.That(toCarol.Header.Returned).IsFalse();
        await Assert.That(toCarol.IsDelivered).IsFalse();
    }

    [Test]
    public async Task GetCurrentMailList_SendersOwnUnreadMail_IsNotNewMailForTheSender()
    {
        var mail = SendPlayerMail(BobId, "Bob", AliceId, "Alice");
        var bob = new CharacterMock { Id = BobId, Name = "Bob", AccountId = 2 };
        bob.Mails = new CharacterMails(bob);
        _worldMock.GetCharacterById(BobId).Returns(bob);

        var list = _mailManager.GetCurrentMailList(BobId);

        await Assert.That(list.ContainsKey(mail.Id)).IsTrue();
        await Assert.That(bob.Mails.UnreadMailCount.Received).IsEqualTo(0);
        await Assert.That(mail.IsDelivered).IsFalse();
    }

    [Test]
    public async Task GetCurrentMailList_ReceivedUnreadMail_IsNewMail()
    {
        var mail = SendPlayerMail(BobId, "Bob", AliceId, "Alice");
        var alice = new CharacterMock { Id = AliceId, Name = "Alice", AccountId = 1 };
        alice.Mails = new CharacterMails(alice);
        _worldMock.GetCharacterById(AliceId).Returns(alice);

        _mailManager.GetCurrentMailList(AliceId);

        await Assert.That(alice.Mails.UnreadMailCount.Received).IsEqualTo(1);
        await Assert.That(mail.IsDelivered).IsTrue();
    }
}
