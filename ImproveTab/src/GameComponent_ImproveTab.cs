using Verse;

namespace Ordo.ImproveTab;

// Saves the tab's toggles and sort with the game, as Nature Tab does
public class GameComponent_ImproveTab : GameComponent
{
    // RimWorld makes one for every new or loaded game, before a loaded game's data is read
    public GameComponent_ImproveTab(Game game)
    {
        MainTabWindow_Improve.ResetChoices();
    }

    public override void ExposeData()
    {
        base.ExposeData();
        MainTabWindow_Improve.ExposeChoices();
    }
}
