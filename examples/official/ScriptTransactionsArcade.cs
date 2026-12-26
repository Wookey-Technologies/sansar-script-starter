using System;
using Sansar.Script;
using Sansar.Simulation;

// Preview test only. Each distinct round number can spend real S$.
// Configure a private store ID in the editor. Never put it in a shared script.
/// <summary>Demonstrates a paid question, a verified prize and recent sales lookup.</summary>
public class ScriptTransactionsArcade : SceneObjectScript
{
    /// <summary>Hidden in-world listing owned by the experience owner.</summary>
    public string ListingId = "";
    /// <summary>Linked wallet that funds prizes.</summary>
    public string WalletName = "rally";
    [EditorVisible(true)]
    private readonly string PrivateStoreId = "";

    private DataStore store;
    private Guid listing;
    private string experience;

    /// <summary>Opens the private store and listens for arcade commands.</summary>
    public override void Init()
    {
        experience = ScenePrivate.SceneInfo.TransactionExperienceId;
        if (String.IsNullOrEmpty(experience) || String.IsNullOrEmpty(WalletName))
        {
            Log.Write("The arcade needs a published experience and a wallet.");
            return;
        }
        if (String.IsNullOrEmpty(PrivateStoreId) || !Guid.TryParse(ListingId, out listing) || listing == Guid.Empty)
        {
            Log.Write("Configure ListingId and PrivateStoreId before playing.");
            return;
        }
        store = ScenePrivate.CreateDataStore(PrivateStoreId);
        if (store != null) ScenePrivate.Chat.Subscribe(Chat.DefaultChannel, OnChat, true);
    }

    private void OnChat(ChatData chat)
    {
        string[] parts = chat.Message.Split(' ');
        if (parts[0] != "/arcade") return;
        AgentPrivate player = ScenePrivate.FindAgent(chat.SourceId);
        if (player == null) return;
        Guid buyer = player.AgentInfo.AvatarUuid;
        if (parts.Length == 2 && parts[1] == "sales")
        {
            ScenePrivate.GetPurchases(listing, buyer, DateTime.UtcNow.AddDays(-30), data =>
            {
                player.SendChat("Sales: " + data.Status + " (" + data.Receipts.Length + ")");
                foreach (var sale in data.Receipts)
                    Log.Write("Paid " + sale.TransactionId + " attempt " + sale.AttemptId + " UTC " + sale.PurchasedAt);
            });
            return;
        }

        int round;
        int answer;
        if (parts.Length != 3 || !Int32.TryParse(parts[1], out round) || round <= 0 || !Int32.TryParse(parts[2], out answer))
        {
            player.SendChat("What is 6 times 7? Use /arcade 1 ANSWER for round 1, or /arcade sales to check payment.");
            return;
        }
        if (!player.Client.SupportsPromptPurchase)
        {
            player.SendChat("Update your client to play.");
            return;
        }

        string key = "attempt-" + buyer.ToString("N") + "-" + round;
        string fresh = Guid.NewGuid().ToString("N");
        // Version zero creates only if absent. A conflict returns the existing attempt.
        store.Store(key, fresh, new DataStore.Options { Version = 0 }, saved =>
        {
            if (saved.Version < 1 || (!saved.Success && String.IsNullOrEmpty(saved.Object)))
            {
                player.SendChat("Cannot verify the saved attempt. Retry this round later.");
                return;
            }
            string attempt = saved.Success ? fresh : saved.Object;
            player.Client.PromptPurchase(listing, attempt, purchase =>
            {
                if (purchase.Status != PromptPurchaseStatus.Purchased)
                {
                    player.SendChat("Checkout: " + purchase.Status + ". Retry the same round if pending.");
                    return;
                }
                PlayOnce(player, purchase.Receipt, answer);
            });
        });
    }

    // The receipt can replay in a copy of this world. Its prize key is unique
    // only within one experience and wallet, so save both with the first win.
    private static string WinRecord(string experienceId, string wallet)
    {
        return "win-" + experienceId.Length + "-" + experienceId + wallet;
    }

    // A single answer per transaction, shared by every instance and copy.
    private void PlayOnce(AgentPrivate player, PurchaseReceipt receipt, int answer)
    {
        string transaction = receipt.TransactionId.ToString("N");
        string wallet = WalletName;
        string win = WinRecord(experience, wallet);
        string answerRecord = answer == 42 ? win : "loss";
        store.Store("answer-" + transaction, answerRecord, new DataStore.Options { Version = 0 }, result =>
        {
            if (!result.Success && (result.Version < 1 || String.IsNullOrEmpty(result.Object)))
            {
                player.SendChat("Could not verify your result. Retry the same round.");
                return;
            }
            string saved = result.Success ? answerRecord : result.Object;
            if (saved != win)
            {
                player.SendChat(saved == "loss" ? "No prize for this round." : "This prize belongs to another arcade. Contact the owner.");
                return;
            }
            // One call per winner. The platform queues payouts and retries uncertain replies.
            // A manual recovery of this same round always reuses its saved prize key.
            ScenePrivate.PayReward(wallet, receipt.BuyerPersonaId, 10, "prize-" + transaction, reward =>
            {
                if (reward.Status == PayRewardStatus.Ok)
                    player.SendChat("Prize paid: S$" + reward.Amount + " (" + reward.TransactionId + ")");
                else if (reward.Status == PayRewardStatus.Pending)
                    player.SendChat("The platform retried. Payment is still uncertain. Check this same round later.");
                else if (reward.Status == PayRewardStatus.Failed)
                    player.SendChat("No prize was paid. This key is closed. Contact the arcade owner.");
                else
                    player.SendChat("Prize: " + reward.Status + ". Retry the same round to check again.");
            });
        });
    }
}
