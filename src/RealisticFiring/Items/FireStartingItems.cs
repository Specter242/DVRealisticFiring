using System;
using System.Collections.Generic;
using System.Linq;
using DV.CabControls;
using DV.Interaction;
using DV.Items;
using DV.Shops;
using DV.Utils;
using HarmonyLib;
using RealisticFiring.Core;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RealisticFiring.Items
{
    internal enum StartingFuelKind { Wood, Rag, WoodCrate, RagBox }

    /// <summary>
    /// Saved stock items with their own bodies and fuel state. Each starts
    /// from a copy of the stock shovel's prefab (the game's item plumbing:
    /// grabbing, storage, saving), stripped of everything that makes it a
    /// shovel: its scoop and coal, its mount anchor and snap points, its
    /// shop restocking, its metal knock, and its grip.
    /// </summary>
    internal static class FireStartingItems
    {
        internal const string Prefix = "RealisticFiring_Starting_";
        internal const int ContainerCapacity = 12;
        private static readonly Dictionary<StartingFuelKind, GameObject> templates = new Dictionary<StartingFuelKind, GameObject>();
        private static readonly string[] ShovelBehaviours = { "Shovel", "ShovelAudio", "ShovelNonPhysicalCoal", "SnappableItem", "ShopRestocker" };
        private static readonly string[] ShovelChildren = { "model", "scoop pivot", "[spawn anchors]", "[visual coal anchor]", "stick", "handle", "[ShovelMountAnchor]" };

        internal static string Name(StartingFuelKind kind) => kind == StartingFuelKind.Wood ? "Split firewood"
            : kind == StartingFuelKind.Rag ? "Lighting rag" : kind == StartingFuelKind.WoodCrate ? "Firewood crate" : "Rag tin";
        internal static bool IsContainer(StartingFuelKind kind) => kind == StartingFuelKind.WoodCrate || kind == StartingFuelKind.RagBox;

        /// <summary>
        /// How each is held and used in VR (SeanJAnimations and Blaze221,
        /// Nexus, 2026-11-12: a crate could be carried, but nothing came out
        /// of it). The shovel these are made from is a two-handed pole whose
        /// use is desktop-only, so a VR hand could never use a crate. Each is
        /// carried in one hand, as the game's own crates are; a crate or tin
        /// used while held (the trigger) puts a piece on top of it; and a
        /// loose piece outranks its crate for the other hand, so it takes the
        /// piece rather than the crate. A piece's use stays desktop-only: it
        /// lays the piece by the door, which a VR hand does itself.
        /// </summary>
        internal static (DV.CabControls.Spec.ItemControllerAttachMethod Attach, DV.CabControls.Spec.ItemUseApproach Use, int Priority) VrGrab(StartingFuelKind kind) =>
            IsContainer(kind)
                ? (DV.CabControls.Spec.ItemControllerAttachMethod.ReparentToController, DV.CabControls.Spec.ItemUseApproach.OneShot, 0)
                : (DV.CabControls.Spec.ItemControllerAttachMethod.ReparentToController, DV.CabControls.Spec.ItemUseApproach.OneShotNonVROnly, 1);
        /// <summary>How an empty crate or tin is filled again (<see cref="StartingSupplySite"/>): set down by any supply place, whichever it came from.</summary>
        internal const string RefillHint = "Set it down beside the free supplies at any engine shed or spawn track to refill it.";

        /// <summary>What an empty crate or tin says when a piece is asked of it.</summary>
        internal static string EmptyNotice(StartingFuelKind kind) =>
            (kind == StartingFuelKind.WoodCrate ? "The crate is empty. " : "The tin is empty. ") + RefillHint;

        /// <summary>
        /// A crate's or tin's description: what is left, how to take one, and
        /// how it refills. In VR a piece comes from holding it and pulling
        /// the trigger (<see cref="VrGrab"/>): a hand reaching in takes hold
        /// of the crate itself, its top being one of the crate's own grab
        /// colliders.
        /// </summary>
        internal static string ContainerDescription(int count, bool vr) =>
            $"Free starting supplies: {count} left. "
            + (vr ? "Hold it and pull the trigger: a piece comes out on top for your other hand. " : "Reach in to take one, or use it while carrying it. ")
            + RefillHint;

        internal static StartingFuelKind Content(StartingFuelKind kind) => kind == StartingFuelKind.WoodCrate ? StartingFuelKind.Wood : StartingFuelKind.Rag;
        internal static bool IsFuel(string path) => path != null && path.StartsWith(Prefix, StringComparison.Ordinal);
        internal static GameObject Load(string path) => Enum.TryParse(path.Substring(Prefix.Length), out StartingFuelKind kind)
            && Enum.IsDefined(typeof(StartingFuelKind), kind) ? Template(kind) : null;

        /// <summary>A container's own mass, kg: a slatted pine crate, a sheet-steel tin.</summary>
        internal static float EmptyMass(StartingFuelKind kind) => kind == StartingFuelKind.WoodCrate ? 3.5f : kind == StartingFuelKind.RagBox ? 2.2f : 0f;
        internal static float ContentMass(StartingFuelKind kind) => kind == StartingFuelKind.WoodCrate ? StarterFuel.PieceMass : 0.05f;

        // Where each is held, against the camera's hand anchor (FovBasedNonVRGrabAnchor):
        // a split carried by its middle, end forward; a rag bunched in the
        // fist; a crate or tin held low in front, both hands.
        private static (Vector3 Position, Vector3 Rotation) Grip(StartingFuelKind kind) =>
            kind == StartingFuelKind.Wood ? (new Vector3(0.02f, -0.02f, 0.06f), new Vector3(8f, -12f, 0f))
            : kind == StartingFuelKind.Rag ? (new Vector3(0f, -0.01f, 0.05f), new Vector3(10f, 25f, 0f))
            : (new Vector3(0f, -0.20f, 0.30f), new Vector3(12f, 0f, 0f));

        internal static GameObject Template(StartingFuelKind kind)
        {
            if (templates.TryGetValue(kind, out var cached) && cached != null) return cached;
            var source = Resources.Load<GameObject>("shovel");
            if (source == null) return null;
            var holder = new GameObject("[RF starting fuel template]"); holder.SetActive(false); Object.DontDestroyOnLoad(holder);
            var copy = Object.Instantiate(source, holder.transform, false);
            copy.name = Prefix + kind;
            foreach (var component in copy.GetComponents<MonoBehaviour>().Where(c => c != null && ShovelBehaviours.Contains(c.GetType().Name)).ToArray())
                Object.DestroyImmediate(component);
            foreach (var name in ShovelChildren)
            {
                var child = copy.transform.Find(name);
                if (child != null) Object.DestroyImmediate(child.gameObject);
            }
            foreach (var col in copy.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(col);

            var body = StartingFuelBody.Build(copy.transform, kind, 0);
            var colliders = StartingFuelBody.AddColliders(copy, kind);
            var spec = copy.GetComponent<DV.CabControls.Spec.Item>();
            spec.colliderGameObjects = colliders.Select(c => c.gameObject).Distinct().ToArray();
            spec.rigidbodyMass = kind == StartingFuelKind.Wood ? StarterFuel.PieceMass : kind == StartingFuelKind.Rag ? 0.05f
                : EmptyMass(kind) + ContainerCapacity * ContentMass(kind);
            spec.preventNestedGrabWhenUnGrabbed = false;
            var grab = VrGrab(kind);
            spec.controllerAttachMethod = grab.Attach;
            spec.precisionGrab = true;
            spec.itemUseApproach = grab.Use;
            spec.interactionPriority = grab.Priority;
            // Not a shovel: no shovel mount, hanger, or belt; no coal; its own knock.
            spec.allowedSnapPointTypes = DV.CabControls.Spec.SnapPointTypes.None;
            spec.coalAmount = 0f;
            var knock = StartingFuelBody.Knock(kind);
            spec.collision = knock;
            spec.itemCollisionSoundCategory = knock != null ? DV.CabControls.Spec.ItemCollisionSoundCategory.Generic
                : DV.CabControls.Spec.ItemCollisionSoundCategory.NeverPlayCollisionSounds;
            var sound = copy.GetComponent<CollisionSound>();
            if (sound != null)
            {
                sound.sound = knock;
                sound.InitializeCollisionSoundCategory(spec.itemCollisionSoundCategory, DV.CabControls.Spec.ItemCollisionSoundCategory.NeverPlayCollisionSounds);
            }
            var anchor = copy.GetComponent<FovBasedNonVRGrabAnchor>();
            if (anchor != null)
            {
                var grip = Grip(kind);
                anchor.localPosition = grip.Position;
                anchor.localRotation = grip.Rotation;
                anchor.fovRotationXOffset = AnimationCurve.Constant(30f, 120f, 0f);
                anchor.fovDistanceOffset = AnimationCurve.Constant(30f, 120f, 0f);
            }

            var inventory = copy.GetComponent<InventoryItemSpec>();
            AccessTools.Field(typeof(InventoryItemSpec), "itemPrefabName").SetValue(inventory, copy.name);
            inventory.NameOverride = Name(kind);
            inventory.IsEssential = false; inventory.ImmuneToDumpster = false;
            inventory.PreviewBounds = StartingFuelBody.Bounds(kind);
            StartingFuelBody.SetIcon(inventory, kind);
            inventory.PreviewPrefab = StartingFuelBody.Build(holder.transform, kind, 0).gameObject;
            // Its icon rendered from that body; the drawn one if that fails.
            ItemIcons.Apply(inventory, inventory.PreviewPrefab, StartingFuelBody.IconView(kind, inventory), copy.name);
            if (copy.GetComponent<ItemSaveData>() == null) copy.AddComponent<ItemSaveData>();
            var fuel = copy.AddComponent<StartingFuelItem>(); fuel.Kind = kind;
            if (kind == StartingFuelKind.Rag)
            {
                // The oil can's and lighter's target: the rag's own body, and
                // round it for the lighter's flame.
                var ignition = copy.AddComponent<SphereCollider>(); ignition.radius = 0.10f; ignition.isTrigger = true;
                fuel.IgnitionCollider = ignition;
                var target = copy.GetComponent<ItemUseTarget>() ?? copy.AddComponent<ItemUseTarget>();
                target.targetColliders = colliders.Concat(new Collider[] { ignition }).ToArray();
            }
            if (kind == StartingFuelKind.Wood || kind == StartingFuelKind.Rag)
            {
                if (copy.GetComponent<StartingFuelPlace>() == null) copy.AddComponent<StartingFuelPlace>();
                var tip = new GameObject(StartingFuelPlace.TipName).transform;
                tip.SetParent(copy.transform, false);
                tip.localPosition = kind == StartingFuelKind.Wood ? new Vector3(0f, 0f, 0.15f) : Vector3.zero;
            }
            Main.Mod.Logger.Log($"Starting fuel '{kind}' made from the shovel: " + string.Join(", ", copy.GetComponents<Component>().Select(c => c.GetType().Name))
                                + (StartingFuelBody.Authored ? "; authored bodies" : "; no effects bundle, simple bodies"));
            templates[kind] = copy;
            return copy;
        }

        /// <summary>
        /// A new item. Station stock is nobody's until a player picks it up
        /// (<see cref="StartingFuelItem"/> claims it then): unclaimed stock is
        /// neither saved nor swept to Lost &amp; Found.
        /// </summary>
        internal static StartingFuelItem Spawn(StartingFuelKind kind, Vector3 position, Quaternion rotation, bool belongsToPlayer = true)
        {
            var template = Template(kind);
            if (template == null) return null;
            var copy = Object.Instantiate(template, position, rotation);
            copy.name = Prefix + kind;
            copy.GetComponent<InventoryItemSpec>().BelongsToPlayer = belongsToPlayer;
            if (belongsToPlayer)
                SingletonBehaviour<StorageController>.Instance.AddItemToWorldStorage(copy.GetComponent<ItemBase>());
            return copy.GetComponent<StartingFuelItem>();
        }

        /// <summary>
        /// A full crate or tin of <paramref name="kind"/> on the ground in
        /// front of the player, theirs to keep (F8, Equipment). Returns a
        /// line for the notice.
        /// </summary>
        internal static string GiveToPlayer(StartingFuelKind kind)
        {
            var camera = PlayerManager.ActiveCamera;
            if (camera == null)
                return "nothing given: the player's camera is missing";
            var view = camera.transform;
            var ahead = Vector3.ProjectOnPlane(view.forward, Vector3.up);
            if (ahead.sqrMagnitude < 1e-4f)
                ahead = Vector3.ProjectOnPlane(view.up, Vector3.up);
            ahead.Normalize();
            var at = view.position + ahead * 0.7f;
            var item = Spawn(kind, at, Quaternion.LookRotation(-ahead, Vector3.up));
            var name = Name(kind).ToLowerInvariant();
            return item != null ? $"a full {name} is in front of you" : $"no {name}: the shovel to make it from is missing";
        }

        /// <summary>Lists every kind among the game's items, where a multiplayer mod finds an item's prefab by name; whether all are listed.</summary>
        internal static bool Register()
        {
            var items = DV.Globals.G?.Items?.items;
            if (items == null) return false;
            var all = true;
            foreach (StartingFuelKind kind in Enum.GetValues(typeof(StartingFuelKind)))
            {
                var spec = Template(kind)?.GetComponent<InventoryItemSpec>();
                if (spec == null) { all = false; continue; }
                if (!items.Contains(spec)) items.Add(spec);
            }
            return all;
        }
    }

    internal sealed class StartingFuelItem : MonoBehaviour, IIgnitable, IInventoryItemLocalizer
    {
        internal static readonly HashSet<StartingFuelItem> Live = new HashSet<StartingFuelItem>();
        /// <summary>
        /// The multiplayer bridge: asks the game simulating this item (<see cref="Remote"/>)
        /// to carry out one of the actions below.
        /// </summary>
        internal static Action<StartingFuelItem, int> SendAction;
        /// <summary>The Multiplayer bridge: whether another player holds or carries this item.</summary>
        internal static Func<StartingFuelItem, bool> HeldRemotely;
        // FillAction (DvMp alone): a crate or tin set down by a supply place on a game that does not simulate it, filled.
        // TookAction (DvMp alone): a player took a piece out into its own hand; the crate's count goes down by one.
        internal const int OilAction = 0, IgniteAction = 1, UseAction = 2, TakeAction = 3, FillAction = 4, TookAction = 5;
        internal const int LastAction = TookAction;

        /// <summary>Another game simulates this item: what is done to it here goes there (<see cref="Net.ItemFollows"/>).</summary>
        internal bool Remote => Net.ItemFollows(Item);
        private void OnEnable() => Live.Add(this);
        private void OnDisable()
        {
            Live.Remove(this);
            // Multiplayer hides the host's copy while another player holds or
            // stows it: when it comes back, it was let go by a remote hand.
            if (!Consumed) { WasHeld = true; WasHeldLocally = false; }
        }
        public StartingFuelKind Kind;
        public SphereCollider IgnitionCollider;
        internal readonly RagFuel Rag = new RagFuel();
        internal int Count = FireStartingItems.ContainerCapacity;
        internal string SupplyId;
        internal bool Consumed;
        internal ItemBase Item => item;
        private ItemBase item;
        private ItemSaveData save;
        internal Vector3 Previous;
        internal bool HavePrevious;
        // Held in the last frame seen, and whether by this machine's player.
        internal bool WasHeld, WasHeldLocally;
        private Transform body;
        private Renderer[] renderers;
        private MaterialPropertyBlock appearance;
        private Transform[] contents;
        private int shownCount = -1;
        private Light flameLight;
        private GameObject flame;
        private float seed;
        private float lastShown = -1f;
        private Collider reach;
        private readonly float[] actionAt = new float[LastAction + 1];

        /// <summary>
        /// Its rigidbody: the game's item's, or its own until the game has
        /// made its cab item (ItemBase.ItemRigidbody is null until then: an
        /// eject that set only that left a fresh piece flying back in through
        /// the door, preview 1.18.0's doorway check).
        /// </summary>
        internal Rigidbody Body
        {
            get
            {
                var game = item != null ? item.ItemRigidbody : null;
                return game != null ? game : GetComponent<Rigidbody>();
            }
        }

        /// <summary>Its velocity at the last physics step, before a strike in this one.</summary>
        internal Vector3 LastVelocity;

        private void FixedUpdate()
        {
            if (Consumed) return;
            var rb = Body;
            if (rb != null) LastVelocity = rb.velocity;
        }

        // Struck something: in a firebox's doorway, thrown in, it goes in
        // (FuelFireboxIntake.Strike). The host decides, as for every entry.
        private void OnCollisionEnter(Collision collision)
        {
            if (Consumed || Held || Remote || collision == null) return;
            FuelFireboxIntake.Strike(this);
            if (!Consumed) Visuals.CabooseStoveTarget.Strike(this);
        }

        internal bool HeldLocally => item != null && item.IsGrabbed();
        internal bool Held => HeldLocally || HeldRemotely != null && HeldRemotely(this);

        private void Request(int action)
        {
            if (Time.unscaledTime < actionAt[action]) return;
            actionAt[action] = Time.unscaledTime + 0.25f;
            SendAction?.Invoke(this, action);
        }
        public bool Ignited => Kind == StartingFuelKind.Rag && Rag.Lit;
        public bool IgnitionAllowed => Kind == StartingFuelKind.Rag && Rag.Oil > 0f && !Rag.Lit && !LevelInfo.IsUnderWater(transform.position);
        public SphereCollider OverlapInteractionCollider => IgnitionCollider;
        public Transform InteractionPoint => transform;
        public Transform GetTransform() => transform;
        public bool Ignite(float strength)
        {
            if (!IgnitionAllowed) return false;
            if (Remote) { Request(IgniteAction); return true; }
            return Rag.Ignite();
        }
        internal void Oil()
        {
            if (Remote) { Request(OilAction); return; }
            if (Kind == StartingFuelKind.Rag) Rag.Soak(RagFuel.OilCapacity);
        }
        internal void ApplyClientTake() => Request(TakeAction);

        /// <summary>
        /// Under DvMp a player reaching into a crate another game simulates makes the piece in its
        /// own hand, as from its own crate, and the crate's game takes one from its count: the
        /// piece made at that game's copy of the crate came out on top of it, not in the hand,
        /// and fell through a cab whose floor that game had not loaded (session 2026-12-06).
        /// Not throttled, so every piece taken is counted.
        /// </summary>
        internal StartingFuelItem TakeOutRemote(Vector3 at)
        {
            if (!FireStartingItems.IsContainer(Kind) || !Remote) return null;
            if (Count <= 0)
            {
                FireController.Announce(FireStartingItems.EmptyNotice(Kind));
                return null;
            }
            var piece = FireStartingItems.Spawn(FireStartingItems.Content(Kind), at, transform.rotation);
            if (piece == null) return null;
            // Shown at once; the crate's game sends the count it keeps.
            Count--;
            SendAction?.Invoke(this, TookAction);
            return piece;
        }

        /// <summary>
        /// A crate or tin set down by a supply place filled (<see cref="StartingSupplySite"/>):
        /// here, or by the game simulating it.
        /// </summary>
        internal void Fill()
        {
            if (!FireStartingItems.IsContainer(Kind) || Count >= FireStartingItems.ContainerCapacity) return;
            if (Remote) { Request(FillAction); return; }
            Count = FireStartingItems.ContainerCapacity;
        }

        /// <summary>Another player's request, carried out where the item is simulated.</summary>
        internal void ApplyAction(int action)
        {
            if (Remote) return;
            if (action == OilAction) Oil();
            else if (action == IgniteAction) Ignite(1f);
            else if (action == UseAction) Use();
            else if (action == TakeAction) TakeOut(null);
            else if (action == FillAction) Fill();
            else if (action == TookAction && FireStartingItems.IsContainer(Kind) && Count > 0) Count--;
        }
        private void Awake()
        {
            item = GetComponent<ItemBase>();
            save = GetComponent<ItemSaveData>();
            save.ItemSaveDataRequested += Save;
            save.ItemSaveDataLoaded += Restore;
            body = transform.Find(StartingFuelBody.BodyName);
            appearance = new MaterialPropertyBlock();
            seed = UnityEngine.Random.value;
            // Each loose piece its own split or crumple.
            if (body != null && (Kind == StartingFuelKind.Wood || Kind == StartingFuelKind.Rag))
                StartingFuelBody.Vary(body, GetComponent<MeshCollider>(), Kind, (int)(seed * 3f) % 3);
            if (body != null) renderers = body.GetComponentsInChildren<Renderer>(true);
            if (FireStartingItems.IsContainer(Kind) && body != null)
                contents = Enumerable.Range(0, FireStartingItems.ContainerCapacity).Select(i => body.Find(StartingFuelBody.SlotName(i))).ToArray();
            GetComponent<InventoryItemSpec>().NameOverride = FireStartingItems.Name(Kind);
            reach = transform.Find(StartingFuelBody.ContentsName)?.GetComponent<Collider>();
        }
        private void Start()
        {
            item = GetComponent<ItemBase>();
            if (item != null) { item.Used += Use; item.Grabbed += OnGrabbed; }
            if (Kind == StartingFuelKind.Rag)
            {
                var light = new GameObject("rag flame"); light.transform.SetParent(transform, false);
                light.transform.localPosition = Vector3.up * 0.06f;
                flameLight = light.AddComponent<Light>(); flameLight.color = new Color(1f, 0.5f, 0.15f); flameLight.range = 1.6f;
                flameLight.shadows = LightShadows.None;
                flame = StartingFuelBody.AddFlame(light.transform, 0.06f, 0.16f);
            }
        }
        private void OnDestroy()
        {
            if (item != null) { item.Used -= Use; item.Grabbed -= OnGrabbed; }
            // Its own material copies (SetState own: true) go with it.
            if (lastShown >= 0f && renderers != null)
                foreach (var r in renderers)
                    if (r != null) foreach (var m in r.sharedMaterials) if (m != null) Destroy(m);
            if (save != null) { save.ItemSaveDataRequested -= Save; save.ItemSaveDataLoaded -= Restore; }
        }

        // Station stock becomes the player's when picked up: saved, and kept
        // where they stash it; left lying loose, cleared away rather than
        // swept to Lost & Found (SupplyLitter).
        private void OnGrabbed(ControlImplBase _)
        {
            var spec = GetComponent<InventoryItemSpec>();
            if (spec == null || spec.BelongsToPlayer || Remote) return;
            spec.BelongsToPlayer = true;
            SingletonBehaviour<StorageController>.Instance.AddItemToWorldStorage(item);
        }

        /// <summary>
        /// Stashed where the game keeps a player's item: aboard a car (in
        /// its cab, on its deck: the car's interior, which the item is
        /// parented to when it settles on any of the car's colliders,
        /// <c>ItemReparentingBase.OnCollisionEnter</c>) or on a home's shelf
        /// (<c>ItemStaticParent</c>). The game saves one aboard with the
        /// car's GUID, its place in the car's frame (<c>StorageSerializer</c>),
        /// and loads it back into that car (<c>StartingItemsController</c>);
        /// it rides with the car, never put to sleep (<c>ItemDisabler</c>)
        /// nor swept to Lost &amp; Found (<c>RespawnOnDrop</c>'s spawn parent).
        /// </summary>
        internal bool Stashed => TrainCar.Resolve(gameObject) != null || GetComponentInParent<ItemStaticParent>() != null;

 internal bool Clears(StorageController storage, float playerDistance)
        {
            if (Consumed || item == null || storage == null) return false;
            var spec = GetComponent<InventoryItemSpec>();
            if (spec == null) return false;
            var belongs = storage.GetBelongingStorage(item);
            var inLostAndFound = belongs != null && belongs == storage.StorageLostAndFound;
            // Inventory, belt, an item container, an installed gadget: any storage but the world's and Lost & Found's.
            var carried = item.IsBoundToPlayer(includeInStashedContainer: true)
                          || belongs != null && belongs != storage.StorageWorld && !inLostAndFound;
            return SupplyPlan.Clears(spec.BelongsToPlayer, inLostAndFound, Held, carried, item.IsSnapped || Stashed, playerDistance);
        }

        /// <summary>
        /// Clears this crate or tin away: out of its storage, so neither
        /// saved nor swept, and gone from the world. The host's (or a game
        /// whose items are its own) alone.
        /// </summary>
        internal void Clear()
        {
            if (Consumed || Remote) return;
            Consumed = true;
            var storage = SingletonBehaviour<StorageController>.Instance;
            if (storage != null && item != null && storage.GetBelongingStorage(item) != null)
                storage.RemoveItemFromStorageItemList(item);
            Destroy(gameObject);
        }

        // A held container's use: a piece out on top of it, for VR hands (the
        // trigger, VrGrab) and anyone carrying it (a grounded one hands a
        // piece straight to the hand, StartingFuelTake).
        private void Use()
        {
            if (!FireStartingItems.IsContainer(Kind)) return;
            if (Remote) { Request(UseAction); return; }
            TakeOut(null);
        }

        /// <summary>Takes one piece out, at the container's mouth; null when it is empty (not for the host's items on a guest).</summary>
        internal StartingFuelItem TakeOut(Vector3? at)
        {
            if (!FireStartingItems.IsContainer(Kind) || Remote) return null;
            if (Count <= 0)
            {
                FireController.Announce(FireStartingItems.EmptyNotice(Kind));
                return null;
            }
            var mouth = at ?? transform.TransformPoint(Vector3.up * (StartingFuelBody.Bounds(Kind).extents.y + 0.12f));
            var piece = FireStartingItems.Spawn(FireStartingItems.Content(Kind), mouth, transform.rotation);
            if (piece == null) return null;
            Count--;
            return piece;
        }

        private void Update()
        {
            if (Consumed) return;
            if (Kind == StartingFuelKind.Rag)
            {
                if (!Remote)
                {
                    if (LevelInfo.IsUnderWater(transform.position)) Rag.Extinguish();
                    Rag.Burn(Time.deltaTime);
                }
                // Oil soaks it dark and glossy; a burning rag scorches.
                var oiled = Rag.Oil / RagFuel.OilCapacity;
                var shown = (Rag.Lit ? 1 : 0) + oiled * 2f;
                if (shown != lastShown)
                {
                    lastShown = shown;
                    StartingFuelBody.SetState(renderers, appearance, Rag.Lit ? 0.25f : 0f, 0f, Rag.Lit ? 0.6f : 0f, oiled, seed, own: true);
                }
                if (flameLight != null)
                {
                    flameLight.gameObject.SetActive(Rag.Lit);
                    flameLight.intensity = 0.9f + 0.25f * Mathf.Sin(Time.time * 19f) * Mathf.Sin(Time.time * 7.3f);
                }
            }
            else if (reach != null && reach.gameObject.layer != gameObject.layer)
            {
                // The game layers an item's own colliders (World_Item, or
                // Grabbed_Item in hand); the contents must follow, or the
                // grabber's pointer passes through them.
                reach.gameObject.layer = gameObject.layer;
            }
            if (contents != null && shownCount != Count)
            {
                shownCount = Count;
                // Empty, the whole crate is what a hand takes hold of.
                if (reach != null) reach.enabled = Count > 0;
                for (var i = 0; i < contents.Length; i++)
                    if (contents[i] != null) contents[i].gameObject.SetActive(i < Count);
                if (item != null && item.ItemRigidbody != null)
                    item.ItemRigidbody.mass = FireStartingItems.EmptyMass(Kind) + Count * FireStartingItems.ContentMass(Kind);
            }
            if (Kind == StartingFuelKind.Wood || Kind == StartingFuelKind.Rag)
            {
                FuelFireboxIntake.Track(this);
                if (!Consumed) Visuals.CabooseStoveTarget.Track(this);
            }
        }

        private Newtonsoft.Json.Linq.JObject Save(Newtonsoft.Json.Linq.JObject data)
        {
            data["rfFuelCount"] = Count; data["rfRagOil"] = Rag.Oil; data["rfRagLit"] = Rag.Lit;
            data["rfSupplyId"] = SupplyId;
            return data;
        }
        private void Restore(Newtonsoft.Json.Linq.JObject data)
        {
            var count = data["rfFuelCount"];
            Count = count?.Type == Newtonsoft.Json.Linq.JTokenType.Integer
                ? (int)Math.Max(0L, Math.Min(FireStartingItems.ContainerCapacity, (long)count)) : FireStartingItems.ContainerCapacity;
            var oil = data["rfRagOil"];
            var oilValue = oil?.Type == Newtonsoft.Json.Linq.JTokenType.Float || oil?.Type == Newtonsoft.Json.Linq.JTokenType.Integer ? (float)oil : 0f;
            Rag.Restore(oilValue, data["rfRagLit"]?.Type == Newtonsoft.Json.Linq.JTokenType.Boolean && (bool)data["rfRagLit"]);
            SupplyId = data["rfSupplyId"]?.Type == Newtonsoft.Json.Linq.JTokenType.String ? (string)data["rfSupplyId"] : null;
        }
        public string GetNameParam() => FireStartingItems.Name(Kind);
        public string GetCustomDescription() => Kind == StartingFuelKind.Wood
                ? "Split firewood. Throw it through the open fire door, or aim at the door and use it to lay it on the grate. Light it with a burning oiled rag."
            : Kind == StartingFuelKind.Rag ? (Rag.Lit ? $"Burning lighting rag, about {Rag.RemainingSeconds:F0} s of oil left. Throw it onto the wood, or into a prepared oil burner."
                : Rag.Oil > 0 ? "Oiled rag. Light it with your lighter, then throw it onto the wood." : "Dry lighting rag. Use the oil can on it, then your lighter.")
            : FireStartingItems.ContainerDescription(Count, VRManager.IsVREnabled());
    }
}
