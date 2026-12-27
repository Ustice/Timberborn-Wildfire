using System.Collections;
using System.IO.Compression;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeAshGathererAdmissionTests
{
    [Theory]
    [InlineData("Folktails")]
    [InlineData("IronTeeth")]
    public void TappersLeaveAshForGatherers(string faction)
    {
        using var post = new FlagWorkplace(faction, tapper: true);
        post.Jobs.Add(post.Gather);
        post.Jobs.Add(post.Ash);
        post.Jobs.Add(post.Idle);
        post.UpdateAsh();
        Assert.Same(post.Gather, post.Jobs[0]);
        Assert.True(post.DeclinesAsh());
    }

    [Theory]
    [InlineData("Folktails")]
    [InlineData("IronTeeth")]
    public void NativeGathererCanSwitchBetweenBothAshGrades(string faction)
    {
        var f = new Fixture(faction);
        var allowed = f.Call(f.Remover, "GetAllowedGoods");
        Assert.Contains("FertileAsh", ((IEnumerable)allowed!).Cast<string>());
        f.Call(f.Flag, "InitializeEntity");
        Assert.True((bool)f.Call(f.Flag, "CanGather", "FertileAshField")!);
        Assert.True((bool)f.Call(f.Flag, "CanGather", "ContaminatedAshField")!);
        Assert.Contains("ContaminatedAsh", ((IEnumerable)allowed!).Cast<string>());

        var dropdown = f.Dropdown();
        f.Call(dropdown, "InitializeEntity");
        Assert.Contains("Fertile ash", ((IEnumerable)f.Property(dropdown, "Items")!).Cast<string>());
        Assert.True((bool)f.Property(dropdown, "HasMultipleOptions")!);
        int changes = 0;
        f.Prioritizer.GetType().GetEvent("PrioritizedGatherableChanged")!.AddEventHandler(f.Prioritizer,
            (EventHandler)((_, _) => changes++));
        f.Call(dropdown, "SetValue", "Fertile ash");
        Assert.Same(f.Ash, f.Property(f.Prioritizer, "PrioritizedGatherable"));
        Assert.Equal(1, changes);
        Assert.Equal("Fertile ash", f.Call(dropdown, "GetValue"));
        Assert.Same(f.Ash, f.Call(f.Prioritizer, "GetGatherable", "FertileAshField")); // Native saved-name lookup.

        f.Call(dropdown, "SetValue", "Contaminated ash");
        Assert.Equal(2, changes);
        Assert.Equal("Contaminated ash", f.Call(dropdown, "GetValue"));
        Assert.Same(f.Tainted, f.Property(f.Prioritizer, "PrioritizedGatherable"));
        Assert.Same(f.Tainted, f.Call(f.Prioritizer, "GetGatherable", "ContaminatedAshField"));

        // Execute the native declaration policy; final Inventory.Initialize needs its engine lifecycle.
        var initializer = f.New("Timberborn.InventorySystem", "InventoryInitializer", f.Goods, null, int.MaxValue, "Inventory:SimpleOutputInventory");
        var outputType = f.T("Timberborn.SimpleOutputBuildings", "SimpleOutputInventoryInitializer");
        var output = RuntimeHelpers.GetUninitializedObject(outputType);
        f.Call(output, "AllowGoodsAsTakeable", initializer, f.Capacity, f.Remover);
        var declarations = ((IEnumerable)f.Field(initializer, "_storableGoodAmounts")!).Cast<object>().ToArray();
        var ash = Assert.Single(declarations, row => (string)f.Property(f.Property(row, "StorableGood")!, "GoodId")! == "FertileAsh");
        Assert.Equal(f.Capacity, f.Property(ash, "Amount"));
        Assert.True((bool)f.Property(f.Property(ash, "StorableGood")!, "Takeable")!);
        Assert.False((bool)f.Property(f.Property(ash, "StorableGood")!, "Givable")!);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void NativeFilteringRequiresBothFactionGoodAndMatchingResourceGroup(bool removeGood)
    {
        var f = new Fixture("Folktails");
        if (removeGood) f.GoodMap.Remove("FertileAsh");
        else f.SetProperty(f.Property(f.Ash, "Yielder")!, "ResourceGroup", "Cuttable");
        f.Call(f.Flag, "InitializeEntity");
        Assert.False((bool)f.Call(f.Flag, "CanGather", "FertileAshField")!);
        Assert.DoesNotContain("FertileAsh", ((IEnumerable)f.Call(f.Remover, "GetAllowedGoods")!).Cast<string>());
        Assert.Null(f.Call(f.Prioritizer, "GetGatherable", "FertileAshField"));
    }

    [Theory]
    [InlineData("Folktails", "Fertile ash", "FertileAsh")]
    [InlineData("IronTeeth", "Contaminated ash", "ContaminatedAsh")]
    public void DisabledOrFullAshWorkYieldsWithoutClearingPriority(string faction, string label, string good)
    {
        var f = new Fixture(faction);
        f.Call(f.Remover, "GetAllowedGoods");
        f.Call(f.Flag, "InitializeEntity");
        var dropdown = f.Dropdown();
        f.Call(dropdown, "InitializeEntity");
        f.Call(dropdown, "SetValue", label);

        int enabled = 0;
        var runtime = NativeRuntimeSettingsTests.CreateRuntime(_ => enabled);
        var type = runtime.GetType().Assembly.GetType("Wildfire.Timberborn.Ash.TimberbornFertileAshFieldWorkplaceBehavior")!;
        var behavior = Activator.CreateInstance(type, runtime)!;
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        void Set(string key, object value) => type.GetField(key, flags)!.SetValue(behavior, value);
        void CheckFallback()
        {
            var decision = f.Call(behavior, "Decide", (object?)null)!;
            Assert.True((bool)f.Property(decision, "ShouldReleaseNow")!);
            Assert.Equal(label, f.Call(dropdown, "GetValue"));
        }

        Set("_prioritizer", f.Prioritizer);
        CheckFallback(); // Disabled. No worker, workplace or inventory should be required.

        enabled = 1;
        using var stock = new NativeReservationFixture(good, NativeManagedTestContext.ProxyContracts);
        stock.Reserve(capacity: true);
        var workplace = RuntimeHelpers.GetUninitializedObject(f.T("Timberborn.WorkSystem", "Workplace"));
        f.T("Timberborn.BaseComponentSystem", "BaseComponent").GetField("<Enabled>k__BackingField", flags)!
            .SetValue(workplace, true);
        Set("_workplace", workplace);
        var output = Activator.CreateInstance(type.Assembly.GetType("Wildfire.Timberborn.Ash.FertileAshOutput")!)!;
        using var components = new NativeFertilizerSatchelFixture(NativeManagedTestContext.ProxyContracts);
        components.AttachCache(output, f.Flag);
        f.Call(output, "InitializeInventory", stock.Inventory);
        f.Call(output, "PostInitializeEntity");
        Set("_output", output);
        // Only builds with routine step messages have a Unity diagnostic to suppress.
        type.GetField("_lastWait", flags)?.SetValue(behavior, "no_ash_capacity");
        CheckFallback();
        Assert.False((bool)stock.Call(stock.Inventory, "HasUnreservedCapacity", stock.Amount)!);
    }

    [Theory]
    [InlineData("Folktails", true)]
    [InlineData("Folktails", false)]
    [InlineData("IronTeeth", true)]
    [InlineData("IronTeeth", false)]
    public void PlantPriorityOffersAshAfterGatheringButBeforeTheIdleWalk(string faction, bool bellUpdatesFirst)
    {
        using var flag = new FlagWorkplace(faction);
        var (offer, gather, routine, idle) = (flag.Bell.Job, flag.Gather, flag.Ash, flag.Idle);
        var list = flag.Jobs;
        list.Add(offer); list.Add(gather); list.Add(idle); list.Add(routine); list.Add(flag.Entry);
        flag.PlaceEntry();

        foreach (var priority in new[] { "Berries", "Fertile ash", "Berries", "Contaminated ash" })
        {
            flag.Select(priority);
            Assert.Equal(priority, flag.Selected);
            flag.UpdateAsh();
            flag.UpdateAsh();
            var expected = priority == "Berries" ? new[] { offer, gather, routine, flag.Entry, idle } : new[] { routine, offer, gather, flag.Entry, idle };
            Assert.Equal(expected, list.Cast<object>());
        }

        // If the worker declines a brigade call, the newly selected job
        // must get the next chance on this same decision.
        void UpdateJobs()
        {
            if (bellUpdatesFirst) flag.UpdateBell();
            flag.UpdateAsh();
            if (!bellUpdatesFirst) flag.UpdateBell();
        }

        flag.Bell.Ringing = true;
        foreach (var priority in new[] { "Berries", "Fertile ash", "Berries" })
        {
            flag.Select(priority);
            UpdateJobs();
            var expected = priority == "Berries" ? new[] { offer, gather, routine, flag.Entry, idle } : new[] { offer, routine, gather, flag.Entry, idle };
            Assert.Equal(expected, list.Cast<object>());

            // Repeated updates must leave a native iterator valid.
            var cursor = list.GetEnumerator();
            UpdateJobs();
            Assert.True(cursor.MoveNext());
        }
        flag.Bell.Ringing = false;
        flag.UpdateBell();
        Assert.Equal(new[] { offer, gather, routine, flag.Entry, idle }, list.Cast<object>());

        // The flag can also register its bell between native gathering and
        // ash. Moving ash across the offer must preserve the other jobs.
        list.Remove(offer);
        list.Insert(1, offer);
        flag.Bell.Ringing = true;
        flag.Select("Contaminated ash");
        UpdateJobs();
        Assert.Equal(new[] { offer, routine, gather, flag.Entry, idle }, list.Cast<object>());
        flag.Bell.Ringing = false;
        flag.UpdateBell();
        Assert.Equal(new[] { routine, gather, offer, flag.Entry, idle }, list.Cast<object>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PlantFallbackFollowsTheFirstIdleCutoffEvenAsOtherJobsChange(bool hasIdle)
    {
        using var flag = new FlagWorkplace("Folktails");
        var (bell, gather, ash, idle) = (flag.Bell, flag.Gather, flag.Ash, flag.Idle);
        var jobs = flag.Jobs;
        var extra = RuntimeHelpers.GetUninitializedObject(gather.GetType());
        flag.Select("Berries");
        flag.Bell.Ringing = true;

        // Components can update before Timberborn has populated the list.
        flag.UpdateBell();
        flag.UpdateAsh();
        Assert.Empty(jobs);

        jobs.Add(gather);
        jobs.Add(bell.Job);
        if (hasIdle) jobs.Add(idle);
        jobs.Add(extra);
        jobs.Add(ash);
        flag.UpdateBell();
        flag.UpdateAsh();
        Assert.Equal(hasIdle ? new[] { bell.Job, gather, ash, idle, extra } : new[] { bell.Job, gather, extra, ash },
            jobs.Cast<object>());

        // Another job registers while the bell is ringing. Keep it when
        // changing priority and restore the offer next to its old neighbor.
        var newcomer = RuntimeHelpers.GetUninitializedObject(gather.GetType());
        jobs.Insert(2, newcomer);
        flag.Select("Fertile ash");
        flag.UpdateAsh();
        Assert.Equal(new[] { bell.Job, ash, gather, newcomer }, jobs.Cast<object>().Take(4));
        flag.Bell.Ringing = false;
        flag.UpdateBell();
        Assert.Equal(hasIdle ? new[] { ash, gather, newcomer, bell.Job, idle, extra }
                             : new[] { ash, gather, newcomer, bell.Job, extra }, jobs.Cast<object>());
    }

    [Fact]
    public void AshPriorityMovesOnlyTheRegisteredJob()
    {
        using var flag = new FlagWorkplace("Folktails");
        var other = EqualNeighbor();
        flag.Jobs.Add(other);
        flag.Jobs.Add(flag.Ash);
        flag.Select("Fertile ash");
        flag.UpdateAsh();
        Assert.Same(flag.Ash, flag.Jobs[0]);
        Assert.Same(other, flag.Jobs[1]);
    }

    [Fact]
    public void PromotionMovesOnlyTheRegisteredOffer()
    {
        using var flag = new FlagWorkplace("IronTeeth");
        var other = EqualNeighbor();
        flag.Jobs.Add(other);
        flag.Jobs.Add(flag.Bell.Job);
        flag.Bell.Ringing = true;
        flag.UpdateBell();
        Assert.Same(flag.Bell.Job, flag.Jobs[0]);
        Assert.Same(other, flag.Jobs[1]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CancellationFindsTheSurvivingNeighborByIdentity(bool keepSuccessor)
    {
        using var flag = new FlagWorkplace("Folktails");
        var jobs = flag.Jobs;
        jobs.Add(flag.Gather);
        jobs.Add(flag.Bell.Job);
        jobs.Add(flag.Idle);
        flag.Bell.Ringing = true;
        flag.UpdateBell();
        if (!keepSuccessor) jobs.RemoveAt(2);
        var other = EqualNeighbor();
        jobs.Insert(1, other);

        flag.Bell.Ringing = false;
        flag.UpdateBell();
        Assert.Same(other, jobs[0]);
        Assert.Same(flag.Gather, jobs[1]);
        Assert.Same(flag.Bell.Job, jobs[2]);
        if (keepSuccessor) Assert.Same(flag.Idle, jobs[3]);
    }

    [Fact]
    public void CancellationDoesNotReinsertAnOfferThatAnotherComponentRemoved()
    {
        using var flag = new FlagWorkplace("IronTeeth");
        var jobs = flag.Jobs;
        jobs.Add(flag.Gather);
        jobs.Add(flag.Bell.Job);
        flag.Bell.Ringing = true;
        flag.UpdateBell();
        var other = EqualNeighbor();
        jobs[0] = other;
        flag.Bell.Ringing = false;
        flag.UpdateBell();
        Assert.Same(other, jobs[0]);
        Assert.Same(flag.Gather, jobs[1]);
    }

    // Model a modded job that compares equal to other jobs. Use the native
    // idle class for its default constructor and concrete Decide method.
    private static readonly Lazy<Type> NeighborType = new(BuildNeighborType);
    private static object EqualNeighbor() => RuntimeHelpers.GetUninitializedObject(NeighborType.Value);

    private static Type BuildNeighborType()
    {
        var work = NativeManagedTestContext.ProxyContracts.LoadNative("Timberborn.WorkSystem");
        var idle = work.GetType("Timberborn.WorkSystem.WaitInsideIdlyWorkplaceBehavior", true)!;
        var assembly = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("OtherJobs"), AssemblyBuilderAccess.Run);
        var job = assembly.DefineDynamicModule("Main").DefineType("OtherJob", TypeAttributes.Public, idle);
        var equals = job.DefineMethod(nameof(Equals), MethodAttributes.Public | MethodAttributes.Virtual,
            typeof(bool), [typeof(object)]).GetILGenerator();
        equals.Emit(OpCodes.Ldc_I4_1);
        equals.Emit(OpCodes.Ret);
        return job.CreateType()!;
    }

    private sealed class FlagWorkplace : IDisposable
    {
        private readonly NativeFertilizerSatchelFixture _native = new(NativeManagedTestContext.ProxyContracts);
        private readonly Fixture _flag;
        private readonly object _dropdown;
        internal NativeBrigadeOffer Bell { get; }
        internal object Gather { get; }
        internal object Ash { get; }
        internal object Entry { get; }
        internal object Idle { get; }
        internal IList Jobs { get; }

        internal FlagWorkplace(string faction, bool tapper = false)
        {
            _flag = new Fixture(faction, tapper);
            _flag.Call(_flag.Remover, "GetAllowedGoods");
            _flag.Call(_flag.Flag, "InitializeEntity");
            _dropdown = _flag.Dropdown();
            _flag.Call(_dropdown, "InitializeEntity");

            var mod = _native.Resources.GetType().Assembly;
            var workplace = RuntimeHelpers.GetUninitializedObject(_flag.T("Timberborn.WorkSystem", "Workplace"));
            Ash = Activator.CreateInstance(mod.GetType("Wildfire.Timberborn.Ash.TimberbornFertileAshFieldWorkplaceBehavior")!,
                new object?[] { NativeRuntimeSettingsTests.CreateRuntime(_ => 1) })!;
            Gather = RuntimeHelpers.GetUninitializedObject(_flag.T("Timberborn.Gathering", "GatherWorkplaceBehavior"));
            Entry = RuntimeHelpers.GetUninitializedObject(mod.GetType("Wildfire.Timberborn.FireResponse.GathererEntry")!);
            NativeFertilizerSatchelFixture.Set(Entry, "_flag", workplace);
            Idle = RuntimeHelpers.GetUninitializedObject(_flag.T("Timberborn.WorkSystem", "WaitInsideIdlyWorkplaceBehavior"));
            var listType = typeof(List<>).MakeGenericType(_flag.T("Timberborn.WorkSystem", "WorkplaceBehavior"));
            Jobs = (IList)Activator.CreateInstance(listType)!;
            Bell = new NativeBrigadeOffer(mod, workplace);
            NativeFertilizerSatchelFixture.Set(workplace, "_workplaceBehaviors", Jobs);
            var output = Activator.CreateInstance(mod.GetType("Wildfire.Timberborn.Ash.FertileAshOutput")!)!;
            _native.AttachCache(workplace, Bell.Job, Ash, _flag.Prioritizer, _flag.Flag, output,
                RuntimeHelpers.GetUninitializedObject(_flag.T("Timberborn.WorkSystem", "NothingToDoInRangeStatus")),
                RuntimeHelpers.GetUninitializedObject(_flag.T("Timberborn.BlockSystem", "BlockObject")));
            _flag.Call(Bell.Job, "Awake");
            _flag.Call(Ash, "Awake");
            _flag.Call(output, "PostInitializeEntity");
        }

        internal void Select(string priority) => _flag.Call(_dropdown, "SetValue", priority);
        internal object? Selected => _flag.Call(_dropdown, "GetValue");
        internal void UpdateBell() => _flag.Call(Bell.Job, "Update");
        internal void PlaceEntry() => _flag.Call(Entry, "PostLoadEntity");
        internal bool DeclinesAsh() =>
            (bool)_flag.Property(_flag.Call(Ash, "Decide", (object?)null)!, "ShouldReleaseNow")!;
        internal void UpdateAsh() => _flag.Call(Ash, "Update");
        public void Dispose() => _native.Dispose();
    }

    private sealed class Fixture
    {
        // Shared context is required by native DispatchProxy contracts, but fixture services are independent.
        private readonly NativeManagedTestContext _native = NativeManagedTestContext.ProxyContracts;
        internal object Remover { get; }
        internal object Flag { get; }
        internal object Prioritizer { get; }
        internal object Ash { get; }
        internal object Tainted { get; }
        internal object Goods { get; }
        internal IDictionary GoodMap { get; }
        internal int Capacity { get; }
        internal Fixture(string faction, bool tapper = false)
        {
            using var zip = ZipFile.OpenRead(Path.Combine(_native.ManagedPath, "../StreamingAssets/Modding/Blueprints.zip"));
            string post = tapper ? "Wood/TappersShack/TappersShack" : "Food/GathererFlag/GathererFlag";
            using var gatherer = Read(zip, $"Buildings/{post}.{faction}.blueprint.json");
            string group = gatherer.RootElement.GetProperty("YieldRemovingBuildingSpec").GetProperty("ResourceGroup").GetString()!;
            Capacity = gatherer.RootElement.GetProperty("SimpleOutputInventorySpec").GetProperty("Capacity").GetInt32();
            using var collection = JsonDocument.Parse(File.ReadAllText(Source($"GoodCollections/GoodCollection.{faction}.blueprint.json")));
            using var common = JsonDocument.Parse(File.ReadAllText(Source("TemplateCollections/TemplateCollection.NaturalResources.Common.blueprint.json")));
            var names = collection.RootElement.GetProperty("GoodCollectionSpec").GetProperty("Goods#append").EnumerateArray().Select(v => v.GetString());
            var files = common.RootElement.GetProperty("TemplateCollectionSpec").GetProperty("Blueprints#append").EnumerateArray().Select(v => v.GetString());
            object AshBlueprint(string id, out object gatherable)
            {
                string path = $"NaturalResources/{id}Field/{id}Field.blueprint";
                Assert.Contains(id, names);
                Assert.Contains(path, files);
                using var definition = JsonDocument.Parse(File.ReadAllText(Source(path + ".json")));
                return Blueprint(definition.RootElement, out gatherable);
            }
            using var commonGoods = Read(zip, "GoodCollections/GoodCollection.Common.blueprint.json");
            Assert.Contains("Berries", commonGoods.RootElement.GetProperty("GoodCollectionSpec").GetProperty("Goods").EnumerateArray().Select(v => v.GetString()));
            using var berriesDefinition = Read(zip, "NaturalResources/Bushes/Blueberry/BlueberryBush.blueprint.json");
            var ashBlueprint = AshBlueprint("FertileAsh", out var ash);
            var taintedBlueprint = AshBlueprint("ContaminatedAsh", out var tainted);
            Tainted = tainted;
            Ash = ash;
            var berriesBlueprint = Blueprint(berriesDefinition.RootElement, out _);
            var collectionService = RuntimeHelpers.GetUninitializedObject(T("Timberborn.TemplateCollectionSystem", "TemplateCollectionService"));
            SetProperty(collectionService, "AllTemplates", Immutable(ashBlueprint.GetType(), ashBlueprint, taintedBlueprint, berriesBlueprint));
            var templates = New("Timberborn.TemplateSystem", "TemplateService", collectionService);
            Goods = RuntimeHelpers.GetUninitializedObject(T("Timberborn.Goods", "GoodService"));
            GoodMap = (IDictionary)Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(typeof(string), T("Timberborn.Goods", "GoodSpec")))!;
            foreach (string id in new[] { "FertileAsh", "ContaminatedAsh" })
            {
                string label = File.ReadLines(Source("Localizations/enUS.csv"))
                    .Single(line => line.StartsWith($"Good.{id}.PluralDisplayName,", StringComparison.Ordinal))
                    .Split(',')[1];
                GoodMap.Add(id, Good(id, label));
            }
            GoodMap.Add("Berries", Good("Berries", "Berries"));
            Set(Goods, "_goodSpecsById", GoodMap);
            Remover = New("Timberborn.Yielding", "YieldRemovingBuilding", templates, Goods);
            var spec = New("Timberborn.Yielding", "YieldRemovingBuildingSpec");
            SetProperty(spec, "ResourceGroup", group);
            Set(Remover, "_yieldRemovingBuildingSpec", spec);
            Flag = New("Timberborn.Gathering", "GathererFlag");
            Set(Flag, "_yieldRemovingBuilding", Remover);
            Prioritizer = New("Timberborn.Gathering", "GatherablePrioritizer");
            Set(Prioritizer, "_yieldRemovingBuilding", Remover);
        }
        internal object Dropdown()
        {
            var describer = New("Timberborn.GoodsUI", "GoodDescriber", null, Goods);
            var loc = NativePersistenceProxy.Create(T("Timberborn.Localization", "ILoc"), (_, args) => args[0]);
            var type = T("Timberborn.GatheringUI", "GatherablePrioritizerDropdownProvider");
            var dropdown = Activator.CreateInstance(type, Flags, null, [describer, loc], null)!;
            Set(dropdown, "_gatherablePrioritizer", Prioritizer);
            Set(dropdown, "_gathererFlag", Flag);
            return dropdown;
        }
        private object Good(string id, string label)
        {
            var good = New("Timberborn.Goods", "GoodSpec");
            SetProperty(good, "Id", id);
            SetProperty(good, "PluralDisplayName", New("Timberborn.LocalizationSerialization", "LocalizedText", label));
            SetProperty(good, "IconSmall", Activator.CreateInstance(T("Timberborn.SpriteOperations", "UISprite"), new object?[] { null })!);
            return good;
        }
        private object Blueprint(JsonElement source, out object gatherable)
        {
            gatherable = New("Timberborn.Gathering", "GatherableSpec");
            var yielder = New("Timberborn.Yielding", "YielderSpec");
            var declared = source.GetProperty("GatherableSpec").GetProperty("Yielder");
            var amount = New("Timberborn.Goods", "GoodAmountSpec");
            SetProperty(amount, "Id", declared.GetProperty("Yield").GetProperty("Id").GetString());
            SetProperty(amount, "Amount", declared.GetProperty("Yield").GetProperty("Amount").GetInt32());
            SetProperty(yielder, "Yield", amount);
            SetProperty(yielder, "ResourceGroup", declared.GetProperty("ResourceGroup").GetString());
            SetProperty(yielder, "YielderComponentName", declared.GetProperty("YielderComponentName").GetString());
            SetProperty(gatherable, "Yielder", yielder);
            var template = New("Timberborn.TemplateSystem", "TemplateSpec");
            string name = source.GetProperty("TemplateSpec").GetProperty("TemplateName").GetString()!;
            SetProperty(template, "TemplateName", name);
            SetProperty(template, "BackwardCompatibleTemplateNames", System.Collections.Immutable.ImmutableArray<string>.Empty);
            var natural = New("Timberborn.NaturalResources", "NaturalResourceSpec");
            SetProperty(natural, "Order", source.GetProperty("NaturalResourceSpec").GetProperty("Order").GetInt32());
            var specs = Array.CreateInstance(T("Timberborn.BlueprintSystem", "ComponentSpec"), 3);
            specs.SetValue(gatherable, 0);
            specs.SetValue(template, 1);
            specs.SetValue(natural, 2);
            var type = T("Timberborn.BlueprintSystem", "Blueprint");
            var blueprint = Activator.CreateInstance(type, name, specs, typeof(System.Collections.Immutable.ImmutableArray<>).MakeGenericType(type).GetField("Empty")!.GetValue(null))!;
            gatherable = type.GetMethods().Single(m => m.Name == "GetSpec" && m.IsGenericMethodDefinition && m.GetParameters().Length == 0).MakeGenericMethod(gatherable.GetType()).Invoke(blueprint, null)!;
            return blueprint;
        }
        private static object Immutable(Type type, params object[] items)
        {
            var array = Array.CreateInstance(type, items.Length); for (int i = 0; i < items.Length; i++) array.SetValue(items[i], i);
            return typeof(System.Collections.Immutable.ImmutableArray).GetMethods().Single(m => m.Name == "Create" && m.IsGenericMethodDefinition && m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType.IsArray).MakeGenericMethod(type).Invoke(null, [array])!;
        }
        internal Type T(string assembly, string name) => _native.LoadNative(assembly).GetType(assembly + "." + name)!;
        internal object New(string assembly, string name, params object?[] args) => Activator.CreateInstance(T(assembly, name), Flags, null, args, null)!;
        internal object? Call(object owner, string name, params object?[] args) => owner.GetType().GetMethods(Flags).Single(m => m.Name == name && m.GetParameters().Length == args.Length).Invoke(owner, args);
        internal object? Property(object owner, string name) => owner.GetType().GetProperty(name, Flags)!.GetValue(owner);
        internal object? Field(object owner, string name) => owner.GetType().GetField(name, Flags)!.GetValue(owner);
        internal void SetProperty(object owner, string name, object? value) => owner.GetType().GetProperty(name, Flags)!.SetValue(owner, value);
        private static void Set(object owner, string name, object? value) => owner.GetType().GetField(name, Flags)!.SetValue(owner, value);
        private static JsonDocument Read(ZipArchive zip, string name) { using var stream = zip.GetEntry(name)!.Open(); return JsonDocument.Parse(stream); }
        private static string Source(string relative)
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            {
                string path = Path.Combine(dir.FullName, "src/Wildfire.Timberborn/Data", relative);
                if (File.Exists(path)) return path;
            }
            throw new FileNotFoundException(relative);
        }
        private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    }
}
