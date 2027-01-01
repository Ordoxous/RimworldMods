using Verse;

namespace Ordo.ImproveTab;

// Saves the Improve page's toggles and sort with the game. Apart from the other pages', as saves from when it was a mod of its
// own have them here.
public class GameComponent_ImproveTab : GameComponent
{
    // RimWorld makes one for every new or loaded game, before a loaded game's data is read
    public GameComponent_ImproveTab(Game game)
    {
        ImprovePage.Instance.ResetChoices();
    }

    public override void ExposeData()
    {
        base.ExposeData();
        ImprovePage.Instance.ExposeChoices();
    }
}
