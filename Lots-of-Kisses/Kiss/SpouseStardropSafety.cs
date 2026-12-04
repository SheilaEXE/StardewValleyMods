using StardewValley;

namespace LotsOfKisses
{
    public partial class ModEntry
    {
        /// <summary>
        /// Check the spouse gift prerequisites without changing the one-time save flag.
        /// Polyamory spouses can also trigger the interaction even when they aren't player.spouse.
        /// The gift itself must remain available through the player's normal interaction.
        /// </summary>
        private bool IsSpouseStardropPending(NPC npc)
        {
            Farmer player = Game1.player;
            if (npc == null || player == null || !player.IsLocalPlayer || !IsCurrentSpouse(npc.Name))
                return false;

            return player.friendshipData.TryGetValue(npc.Name, out Friendship friendship)
                && friendship != null
                && friendship.Points >= 3125
                && !player.mailReceived.Contains("CF_Spouse");
        }
    }
}
