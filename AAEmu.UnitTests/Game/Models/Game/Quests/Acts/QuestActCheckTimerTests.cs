using System.Reflection;

using AAEmu.Commons.Utils;
using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Quests;
using AAEmu.Game.Models.Game.Quests.Acts;
using AAEmu.Game.Models.Game.Quests.Static;
using AAEmu.Game.Models.Game.Quests.Templates;
using AAEmu.Game.Models.Game.Units;

namespace AAEmu.UnitTests.Game.Models.Game.Quests.Acts;

/// <summary>
/// OnTimerExpired and OnQuestStepChanged are raised on the owner's events for every quest the player has,
/// so a CheckTimer act must only react to events of its own quest.
/// </summary>
[NotInParallel]
public class QuestActCheckTimerTests
{
    private const uint OwnerId = 1u;
    private const uint TimedQuestId = 5442u; // Tofu Delivery, 90 s CheckTimer act in its Start component
    private const uint OtherQuestId = 1234u;

    private static readonly FieldInfo s_questManagerInstanceField = GetInstanceField<QuestManager>();
    private static readonly FieldInfo s_taskManagerInstanceField = GetInstanceField<TaskManager>();

    private QuestManager _questManager;
    private object _previousQuestManager;
    private object _previousTaskManager;
    private ICharacter _owner;

    [Before(Test)]
    public void Setup()
    {
        // QuestActCheckTimer and Task.Cancel reach their managers through the singletons.
        _questManager = new QuestManager(Mock.Of<ITaskManager>().Object, Mock.Of<IZoneManager>().Object);
        var mockTickManager = Mock.Of<ITickManager>();
        mockTickManager.OnTick.Returns(new TickManager.TickEventHandler());
        _previousQuestManager = s_questManagerInstanceField.GetValue(null);
        _previousTaskManager = s_taskManagerInstanceField.GetValue(null);
        s_questManagerInstanceField.SetValue(null, _questManager);
        s_taskManagerInstanceField.SetValue(null, new TaskManager(mockTickManager.Object));

        var mockOwner = Mock.Of<ICharacter>();
        mockOwner.Id.Returns(OwnerId);
        mockOwner.Name.Returns("TestPlayer");
        mockOwner.Events.Returns(new UnitEvents());
        mockOwner.Quests.Returns(new CharacterQuests(null));
        _owner = mockOwner.Object;
    }

    [After(Test)]
    public void Teardown()
    {
        s_questManagerInstanceField.SetValue(null, _previousQuestManager);
        s_taskManagerInstanceField.SetValue(null, _previousTaskManager);
    }

    [Test]
    public async Task OnTimerExpired_OtherQuestsTimer_DoesNotFailThisQuest()
    {
        var timedQuest = StartTimedQuest(TimedQuestId, 33090u);
        var otherTimedQuest = StartTimedQuest(OtherQuestId, 33091u);

        // The other quest's timer runs out first
        _questManager.OnTimerExpired(_owner, OtherQuestId);

        await Assert.That(otherTimedQuest.Step).IsEqualTo(QuestComponentKind.Fail);
        await Assert.That(timedQuest.Step).IsEqualTo(QuestComponentKind.Start);
        await Assert.That(HasTimer(TimedQuestId)).IsTrue();
    }

    [Test]
    public async Task OnTimerExpired_OwnTimer_FailsQuestAndRemovesTimer()
    {
        var timedQuest = StartTimedQuest(TimedQuestId, 33090u);

        _questManager.OnTimerExpired(_owner, TimedQuestId);

        await Assert.That(timedQuest.Step).IsEqualTo(QuestComponentKind.Fail);
        await Assert.That(HasTimer(TimedQuestId)).IsFalse();
    }

    [Test]
    [Arguments(QuestComponentKind.Ready)]
    [Arguments(QuestComponentKind.Reward)]
    [Arguments(QuestComponentKind.Drop)]
    [Arguments(QuestComponentKind.Fail)]
    public async Task OnQuestStepChanged_OtherQuestEnds_KeepsThisQuestsTimer(QuestComponentKind otherQuestStep)
    {
        var timedQuest = StartTimedQuest(TimedQuestId, 33090u);

        // Another (untimed) quest of the same player reaches an end state
        _owner.Events.OnQuestStepChanged(_owner, new OnQuestStepChangedArgs { QuestId = OtherQuestId, Step = otherQuestStep });

        await Assert.That(HasTimer(TimedQuestId)).IsTrue();

        // The handler is still subscribed, so the quest can still fail when its own timer runs out
        _questManager.OnTimerExpired(_owner, TimedQuestId);
        await Assert.That(timedQuest.Step).IsEqualTo(QuestComponentKind.Fail);
    }

    [Test]
    [Arguments(QuestComponentKind.Ready)]
    [Arguments(QuestComponentKind.Reward)]
    [Arguments(QuestComponentKind.Drop)]
    public async Task OnQuestStepChanged_ThisQuestEnds_RemovesTimerAndUnsubscribes(QuestComponentKind step)
    {
        var timedQuest = StartTimedQuest(TimedQuestId, 33090u);

        timedQuest.Step = step;

        await Assert.That(HasTimer(TimedQuestId)).IsFalse();

        // A late timeout event no longer fails the quest
        _questManager.OnTimerExpired(_owner, TimedQuestId);
        await Assert.That(timedQuest.Step).IsEqualTo(step);
    }

    /// <summary>
    /// Creates an active quest in the Start step with a QuestActCheckTimer act and runs its InitializeAction,
    /// which starts the timer and subscribes the act to the owner's events, like accepting the quest does.
    /// </summary>
    private Quest StartTimedQuest(uint questId, uint actId)
    {
        var quest = new Quest(
            null,
            _owner,
            _questManager,
            Mock.Of<ITaskManager>().Object,
            Mock.Of<ISkillManager>().Object,
            Mock.Of<IExpressTextManager>().Object,
            Mock.Of<IWorldManager>().Object)
        { TemplateId = questId };
        quest.Step = QuestComponentKind.Start;
        _owner.Quests.ActiveQuests.Add(questId, quest);

        var componentTemplate = new QuestComponentTemplate(null) { Id = actId + 100_000u, KindId = QuestComponentKind.Start };
        var actTemplate = new QuestActCheckTimer(componentTemplate) { ActId = actId, DetailId = actId, LimitTime = 90_000, ForceChangeComponent = true };
        var step = new QuestStep(QuestComponentKind.Start, quest);
        var component = new QuestComponent(step, componentTemplate);
        var questAct = new QuestAct(component, actTemplate);
        component.Acts.Add(questAct);

        actTemplate.InitializeAction(quest, questAct);
        return quest;
    }

    private bool HasTimer(uint questId)
    {
        return _questManager.QuestTimeoutTask.TryGetValue(OwnerId, out var timers) && timers.ContainsKey(questId);
    }

    private static FieldInfo GetInstanceField<T>() where T : class
    {
        return typeof(Singleton<T>).GetField("s_instance", BindingFlags.Static | BindingFlags.NonPublic)
               ?? throw new MissingFieldException(typeof(Singleton<T>).FullName, "s_instance");
    }
}
