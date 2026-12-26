using Lidgren.Network;

// The tutorial campaign: the missions after the first one (FirstMission.cs), tut_02 to tut_05 of Quests/quests_tutorial.
//
// What is from the game: the four missions, their goals and order, where each one is played (the "missions" config: tut_02 and tut_04
// in the open world, tut_03 in the dungeon Dungeon_tut_03 "Forward Base", tut_05 in Dungeon_tut_05 "Catipede Nest"), the sergeant's
// talks (conversations tut_02_start to tut_05_firstKillGoal0 and the campaign talk tutorial-quests-complete), the lines the cats say
// when a mission's target is first met (dialogueOnFirstEncounterGoal0), and the Mission Transport as the place where each mission is
// taken, "radioed" from the field after an open-world one (ClientMissionsPickFollowUpMission).
//
// What is rebuilt: the server logic (the original's is not in the client), the two dungeons and the open-world targets
// (docs\tutorial-campaign.md), when the campaign talk plays, and that the chain can stay optional (quests.json "campaignLocksPub").
public static class TutorialCampaign
{
    public const int LastMission = 5;
    // Said by the client itself in Rebel City once tut_05 is in the quest history (its own map events).
    public const string GraduationConversation = "tut_06";
    public const string CampaignConversation = "tutorial-quests-complete";
    private const string EncounterEvent = "onFirstEncounterGoal0";
    private const float EncounterRange = 24f;

    public sealed class Step
    {
        public Step(int number, string dungeon, string startConversation, string completeConversation)
        {
            Number = number;
            QuestId = "tut_0" + number;
            Dungeon = dungeon;
            StartConversation = startConversation;
            CompleteConversation = completeConversation;
        }

        public int Number { get; }
        public string QuestId { get; }
        // Dungeon terrain of the mission; "" = the open world.
        public string Dungeon { get; }
        public string StartConversation { get; }
        public string CompleteConversation { get; }
        public bool InWorld => Dungeon.Length == 0;
    }

    private static readonly Step[] steps =
    {
        new Step(2, "", "tut_02_start", "tut_02_complete"),
        new Step(3, "Dungeon_tut_03", "tut_03_start", "tut_03_firstKillGoal0"),
        new Step(4, "", "tut_04_start", "tut_04_complete"),
        new Step(LastMission, "Dungeon_tut_05", "tut_05_start", "tut_05_firstKillGoal0")
    };

    private static readonly object gate = new object();
    private static readonly Dictionary<long, DateTime> nextLook = new();
    // Since when the plane of a peer is flying here (the talk waits for the screen to be up).
    private static readonly Dictionary<long, DateTime> flyingSince = new();
    private static readonly HashSet<(long Peer, string Quest)> heard = new();
    private static Action<string, string> log = (_, _) => { };

    public static void Start(Action<string, string> log) => TutorialCampaign.log = log;

    public static IReadOnlyList<Step> Steps => steps;

    // The campaign mission of a quest or instance id (null: not one of them).
    public static Step? Find(string? questId)
    {
        if (string.IsNullOrEmpty(questId)) return null;
        string config = QuestCatalog.Parse(questId).ConfigId;
        return steps.FirstOrDefault(s => s.QuestId == questId || s.QuestId == config);
    }

    // The mission this account can take now: null while the tutorial or the first mission is open, and after the last one.
    // Needs the account scope.
    public static Step? Next()
    {
        (bool open, int done) = Accounts.Read(d => (d.FinishedDungeons.Count > 0 && d.Quests.FirstMission != "active",
            Math.Max(1, d.Quests.Campaign)));
        if (!open || done >= LastMission) return null;
        Step step = steps[done - 1];          // steps[0] is mission 2
        return QuestCatalog.Get(step.QuestId) == null ? null : step;
    }

    // The next mission, when it was taken and is not finished. Needs the account scope.
    public static Step? Taken()
    {
        Step? step = Next();
        return step != null && Accounts.Read(d => d.Quests.Active.ContainsKey(step.QuestId)) ? step : null;
    }

    // The tutorial quests the account counts as done: the quest history of the client and the requirements of the Pub read it.
    // Called inside Accounts.Read / Change.
    public static List<string> History(bool tutorialFinished, QuestSave quests)
    {
        var list = new List<string>();
        if (!tutorialFinished || quests.FirstMission == "active") return list;
        int done = Math.Max(1, quests.Campaign);
        bool locks = QuestSettingsFile.Current.CampaignLocksPub;
        foreach (string id in QuestCatalog.TutorialQuests)
        {
            Step? step = Find(id);
            if (id == FirstMission.QuestId) list.Add(id);
            else if (step != null)
            {
                if (step.Number <= done) list.Add(id);
            }
            // tut_complete is what opens the Pub; tut_campaign is "finish tut_05" itself.
            else if (done >= LastMission || (!locks && id == "tut_complete")) list.Add(id);
        }
        return list;
    }

    // The Mission Transport gave the mission: it is taken and becomes the tracked quest. Needs the account scope.
    public static void Accept(NetServer server, NetConnection connection, Step step)
    {
        Accounts.Change(d =>
        {
            if (!d.Quests.Active.ContainsKey(step.QuestId))
            {
                d.Quests.Done.Remove(step.QuestId);
                d.Quests.Active[step.QuestId] = new ActiveQuest
                {
                    ConfigId = step.QuestId,
                    Seed = 0,
                    AcceptedTicks = DateTime.UtcNow.Ticks,
                    EndTicks = DateTime.MaxValue.Ticks,
                    Progress = new List<float> { 0f }
                };
                d.Quests.CampaignTalk = "";
            }
            d.Quests.ActiveQuestId = step.QuestId;
            return 0;
        });
        PlayerQuests.Send(server, connection, null);
        ActiveQuests.Send(server, connection, step.QuestId);
        WorldServer.ActiveQuestChanged(connection, step.QuestId, 0.0);
        log("QUEST", PlayerSessions.NameOf(connection) + " took the tutorial mission " + step.QuestId);
    }

    // The pilot flies into the open-world carrier of the dungeon of their next mission: the mission is taken, as the Mission
    // Transport would, so the run counts.
    public static void AcceptAtCarrier(NetServer server, NetConnection connection, string dungeonType)
    {
        using Accounts.Scope scope = Accounts.UseFor(connection);
        Step? step = Next();
        if (step == null || !step.Dungeon.Equals(dungeonType, StringComparison.OrdinalIgnoreCase) || Taken() != null) return;
        Accept(server, connection, step);
    }

    // A kill was counted. True when it finished the taken mission: the quest list has been sent. Needs the account scope.
    public static bool TryComplete(NetServer server, NetConnection connection)
    {
        Step? step = Taken();
        QuestDef? def = step == null ? null : QuestCatalog.Get(step.QuestId);
        if (step == null || def == null) return false;
        bool ready = Accounts.Read(d =>
        {
            if (!d.Quests.Active.TryGetValue(step.QuestId, out ActiveQuest? quest)) return false;
            for (int i = 0; i < def.Goals.Count; i++)
            {
                if ((i < quest.Progress.Count ? quest.Progress[i] : 0f) < def.Goals[i].Target) return false;
            }
            return true;
        });
        if (!ready) return false;

        Accounts.Change(d =>
        {
            d.Quests.Active.Remove(step.QuestId);
            d.Quests.Done[step.QuestId] = DateTime.UtcNow.Ticks;
            d.Quests.Completed++;
            d.Quests.Campaign = step.Number;
            return 0;
        });

        if (connection.Status == NetConnectionStatus.Connected)
        {
            NetOutgoingMessage splash = server.CreateMessage();
            CraftingWire.WriteQuestCompletion(splash, step.QuestId, new QuestReward(), Array.Empty<string>());
            server.SendMessage(splash, connection, NetDeliveryMethod.ReliableOrdered, 0);
        }
        var finished = new List<string> { step.QuestId };
        if (step.Number >= LastMission) finished.Add("tut_complete");
        PlayerQuests.Send(server, connection, finished);
        Accounts.Change(d =>
        {
            // Same as the first mission: "never chosen", so the world picks the island mission next time.
            if (string.IsNullOrEmpty(d.Quests.ActiveQuestId)) d.Quests.ActiveQuestId = null;
            return 0;
        });

        Conversations.Start(server, connection, step.CompleteConversation, log);
        // "It's possible to radio the Mission Transport": the next mission can be picked from where the player is.
        if (step.Number < LastMission) MissionUpdates.PickFollowUp(server, connection, log, true);
        log("QUEST", PlayerSessions.NameOf(connection) + " finished the tutorial mission " + step.QuestId);
        return true;
    }

    // /reset_tutorial: the campaign starts over with the first mission. Called inside Accounts.Change by the caller below.
    public static void Reset()
    {
        Accounts.Change(d =>
        {
            d.Quests.Campaign = 0;
            d.Quests.CampaignTalk = "";
            d.Quests.CampaignBriefed = false;
            foreach (Step step in steps)
            {
                d.Quests.Active.Remove(step.QuestId);
                d.Quests.Done.Remove(step.QuestId);
            }
            if (Find(d.Quests.ActiveQuestId) != null) d.Quests.ActiveQuestId = null;
            return 0;
        });
    }

    // The client closed a conversation: after its graduation talk, the sergeant briefs the campaign once.
    public static void ConversationClosed(NetServer server, NetConnection connection, string id)
    {
        if (!string.Equals(id, GraduationConversation, StringComparison.Ordinal)) return;
        using Accounts.Scope scope = Accounts.UseFor(connection);
        if (!Accounts.Read(d => d.Quests.Campaign >= LastMission && !d.Quests.CampaignBriefed)) return;
        Accounts.Change(d =>
        {
            d.Quests.CampaignBriefed = true;
            return 0;
        });
        Conversations.Start(server, connection, CampaignConversation, log);
    }

    // Tick of the open world (terrain null) and of the dungeons, for the members of one of them. The returned actions look at each
    // player outside the caller's lock: they touch the account.
    public static void CollectDue(NetServer server, IReadOnlyList<NetConnection> members, string? terrain, List<Action> due)
    {
        DateTime now = DateTime.UtcNow;
        lock (gate)
        {
            foreach (NetConnection connection in members)
            {
                if (connection.Status != NetConnectionStatus.Connected) continue;
                long id = connection.RemoteUniqueIdentifier;
                if (nextLook.TryGetValue(id, out DateTime next) && now < next) continue;
                nextLook[id] = now.AddSeconds(0.75);
                NetConnection who = connection;
                due.Add(() => Look(server, who, terrain));
            }
        }
    }

    public static void Forget(long peer)
    {
        lock (gate)
        {
            nextLook.Remove(peer);
            flyingSince.Remove(peer);
            heard.RemoveWhere(h => h.Peer == peer);
        }
    }

    // The sergeant's start talk in the place of the mission, and the cats' line when the target is first met.
    private static void Look(NetServer server, NetConnection connection, string? terrain)
    {
        if (connection.Status != NetConnectionStatus.Connected) return;
        long peer = connection.RemoteUniqueIdentifier;
        if (!Game.GetPlane(peer, out float x, out float y, out bool alive, out _) || !alive)
        {
            lock (gate) flyingSince.Remove(peer);
            return;
        }
        DateTime since;
        lock (gate)
        {
            if (!flyingSince.TryGetValue(peer, out since)) flyingSince[peer] = since = DateTime.UtcNow;
        }
        if ((DateTime.UtcNow - since).TotalSeconds < 1.5) return;

        using Accounts.Scope scope = Accounts.UseFor(connection);
        string questId;
        if (FirstMission.IsActive())
        {
            // The first mission has its own start talk (FirstMission.cs); only the cats' line is here.
            if (terrain != null) return;
            questId = FirstMission.QuestId;
        }
        else
        {
            Step? step = Taken();
            if (step == null || !string.Equals(step.Dungeon, terrain ?? "", StringComparison.OrdinalIgnoreCase)) return;
            questId = step.QuestId;
            if (Accounts.Read(d => d.Quests.CampaignTalk != step.QuestId))
            {
                Accounts.Change(d =>
                {
                    d.Quests.CampaignTalk = step.QuestId;
                    return 0;
                });
                Conversations.Start(server, connection, step.StartConversation, log);
                return;
            }
        }

        lock (gate)
        {
            if (heard.Contains((peer, questId))) return;
        }
        QuestDef? def = QuestCatalog.Get(questId);
        if (def == null || def.Goals.Count == 0 || def.Goals[0].Units.Count == 0) return;
        // The game's own distance for an encounter with that unit (its questEncounterDistance, else the larger of its camera radius and the
        // global minimum); the old fixed range is only for a unit the game data does not know.
        float range = UnitData.QuestEncounterDistance(def.Goals[0].Units[0], EncounterRange);
        int target = Enemies.NearestOfTemplate(connection, def.Goals[0].Units[0], x, y, range, out _, out _);
        if (target == 0) return;
        lock (gate) heard.Add((peer, questId));
        if (QuestDialogues.Show(server, connection, questId, EncounterEvent, target))
            log("QUEST", PlayerSessions.NameOf(connection) + ": met the target of " + questId);
    }
}
