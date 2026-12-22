using System.Reflection;
using System.Runtime.CompilerServices;
using AAEmu.Commons.Utils;
using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Managers.Id;
using AAEmu.Game.Core.Managers.UnitManagers;
using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.GameData;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.DoodadObj;
using AAEmu.Game.Models.Game.DoodadObj.Details;
using AAEmu.Game.Models.Game.DoodadObj.Templates;
using AAEmu.Game.Models.Game.Items;
using AAEmu.Game.Models.Game.Items.Containers;
using AAEmu.Game.Models.Game.Items.Templates;
using AAEmu.Game.Utils;
using AAEmu.UnitTests.Utils.Mocks;

namespace AAEmu.UnitTests.Utils;

/// <summary>
/// Installs an empty ItemManager, ItemGameData, DoodadManager and QuestManager as the singletons, so tests can create characters
/// with a working Inventory and register items by id. Item containers get their ids from an in-memory ContainerIdManager that
/// never reads the database. Dispose restores the previous singletons.
/// Tests using this must be [NotInParallel].
/// </summary>
public sealed class ItemTestScope : IDisposable
{
    private static readonly FieldInfo s_itemInstance = InstanceField<ItemManager>();
    private static readonly FieldInfo s_doodadInstance = InstanceField<DoodadManager>();
    private static readonly FieldInfo s_questInstance = InstanceField<QuestManager>();
    private static readonly FieldInfo s_itemGameDataInstance = InstanceField<ItemGameData>();
    private static readonly FieldInfo s_containerIdInstance =
        typeof(ContainerIdManager).GetField("_instance", BindingFlags.Static | BindingFlags.NonPublic)!;

    private readonly object _previousItemManager;
    private readonly object _previousDoodadManager;
    private readonly object _previousQuestManager;
    private readonly object _previousItemGameData;
    private readonly object _previousContainerIdManager;

    private readonly Dictionary<uint, ItemTemplate> _templates = [];
    private readonly Dictionary<ulong, Item> _allItems = [];
    private readonly Dictionary<uint, List<DoodadFunc>> _funcsByGroups = [];
    private readonly Dictionary<string, Dictionary<uint, DoodadFuncTemplate>> _funcTemplates = [];
    private readonly Dictionary<uint, DoodadFuncConsumeChangerItem> _consumeChangerItems = [];

    public ItemManager ItemManager { get; }

    public ItemTestScope()
    {
        _previousItemManager = s_itemInstance.GetValue(null);
        _previousDoodadManager = s_doodadInstance.GetValue(null);
        _previousQuestManager = s_questInstance.GetValue(null);
        _previousItemGameData = s_itemGameDataInstance.GetValue(null);
        _previousContainerIdManager = s_containerIdInstance.GetValue(null);

        // A ContainerIdManager with no tables to read, so Initialize() starts from an empty id set without opening MySQL
        var containerIdManager = new ContainerIdManager();
        typeof(IdManager).GetField("_objTables", BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(containerIdManager, new string[0, 0]);
        containerIdManager.Initialize();
        s_containerIdInstance.SetValue(null, containerIdManager);

        ItemManager = new ItemManager(
            Mock.Of<ISkillManager>().Object,
            Mock.Of<IItemIdManager>().Object,
            Mock.Of<IContainerIdManager>().Object,
            Mock.Of<ILocalizationManager>().Object,
            Mock.Of<ITaskManager>().Object,
            Mock.Of<IWorldManager>().Object);
        SetField(ItemManager, "_templates", _templates);
        SetField(ItemManager, "_allItems", _allItems);
        SetField(ItemManager, "_allPersistentContainers", new Dictionary<ulong, ItemContainer>());

        var doodadManager = (DoodadManager)RuntimeHelpers.GetUninitializedObject(typeof(DoodadManager));
        SetField(doodadManager, "_funcsByGroups", _funcsByGroups);
        SetField(doodadManager, "_funcTemplates", _funcTemplates);
        SetField(doodadManager, "_phaseFuncs", new Dictionary<uint, List<DoodadPhaseFunc>>());
        SetField(doodadManager, "_doodadFuncConsumeChangerItem", _consumeChangerItems);

        var questManager = new QuestManager(Mock.Of<ITaskManager>().Object, Mock.Of<IZoneManager>().Object);

        // No item grade buffs, so equipping or removing gear doesn't need any skill data
        var itemGameData = new ItemGameData();
        SetField(itemGameData, "_itemGradeBuffs", new Dictionary<uint, Dictionary<byte, uint>>());

        s_itemInstance.SetValue(null, ItemManager);
        s_itemGameDataInstance.SetValue(null, itemGameData);
        s_doodadInstance.SetValue(null, doodadManager);
        s_questInstance.SetValue(null, questManager);
    }

    public void Dispose()
    {
        s_itemInstance.SetValue(null, _previousItemManager);
        s_doodadInstance.SetValue(null, _previousDoodadManager);
        s_questInstance.SetValue(null, _previousQuestManager);
        s_itemGameDataInstance.SetValue(null, _previousItemGameData);
        s_containerIdInstance.SetValue(null, _previousContainerIdManager);
    }

    /// <summary>
    /// Creates a character with a full set of (empty) item containers
    /// </summary>
    public CharacterMock CreateCharacter(uint id, uint objId)
    {
        var character = new CharacterMock { Id = id, ObjId = objId, Name = $"Character{id}" };
        character.Inventory = new Inventory(character);
        character.Inventory.Bag.ContainerSize = 50;
        return character;
    }

    /// <summary>
    /// Creates an item, registers its template and makes it findable by ItemManager.GetItemByItemId()
    /// </summary>
    public Item CreateItem(ulong id, ItemTemplate template)
    {
        _templates[template.Id] = template;
        var item = (Item)Activator.CreateInstance(template.ClassType, id, template, 1)!;
        _allItems[id] = item;
        return item;
    }

    public void AddFuncTemplate(uint groupId, string funcType, DoodadFuncTemplate template)
    {
        if (!_funcTemplates.TryGetValue(funcType, out var funcs))
        {
            funcs = [];
            _funcTemplates.Add(funcType, funcs);
        }

        funcs[template.Id] = template;
        if (!_funcsByGroups.TryGetValue(groupId, out var group))
        {
            group = [];
            _funcsByGroups.Add(groupId, group);
        }

        group.Add(new DoodadFunc { GroupId = groupId, FuncId = template.Id, FuncType = funcType });
    }

    public void AllowConsumeChangerItem(uint consumeChangerId, uint itemTemplateId)
    {
        var id = (uint)_consumeChangerItems.Count + 1;
        _consumeChangerItems.Add(id, new DoodadFuncConsumeChangerItem { Id = id, DoodadFuncConsumeChangerId = consumeChangerId, ItemId = itemTemplateId });
    }

    private static FieldInfo InstanceField<T>() where T : class =>
        typeof(Singleton<T>).GetField("s_instance", BindingFlags.Static | BindingFlags.NonPublic)!;

    private static void SetField(object obj, string fieldName, object value)
    {
        var field = obj.GetType().GetField(fieldName, BindingFlags.NonPublic | BindingFlags.Instance)
            ?? throw new MissingFieldException(obj.GetType().FullName, fieldName);
        field.SetValue(obj, value);
    }
}
