using System.Linq;
using FakeUnity;
using RageRoom;
using UnityEngine;
using UnityEngine.UI;

static class AW_RedMenus
{
    // The HUD is red, so a menu colour may be red, orange, amber or pale, never blue, violet or pink.
    static void Warm(Color c, string what) =>
        T.Check(c.r > 0.9f && c.b <= c.g + 0.1f, what + " is not in the red family: " + c.r + ", " + c.g + ", " + c.b);

    [Test]
    static void AW01_TheThemesHighlightsAreRed()
    {
        UiTheme theme = UiTheme.Default();
        Warm(theme.accent, "accent");
        Warm(theme.accent2, "accent2");
    }

    [Test]
    static void AW02_TheArmorysFourGroupsAreWarmAndToldApart()
    {
        for (int i = 0; i < 4; i++)
        {
            Color a = WeaponCard.GroupColour(i);
            Warm(a, "group " + i);
            for (int j = i + 1; j < 4; j++)
            {
                Color b = WeaponCard.GroupColour(j);
                T.Check(Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) >= 0.2f, "groups " + i + " and " + j + " look the same");
            }
        }
    }

    [Test]
    static void AW03_ARedMenuButtonShowsTopRightOnADesktopToo()
    {
        Room.Build(mobile: false);
        Sim.Step();
        PauseButton button = Sim.FindAll<PauseButton>().First();
        var rect = (RectTransform)button.transform;
        T.Check(rect.anchorMin.x == 1f && rect.anchorMin.y == 1f, "top right");
        LiquidPanel face = button.GetComponentsInChildren<LiquidPanel>(true).FirstOrDefault();
        T.Check(face != null && face.gameObject.activeInHierarchy, "no red face on the button");
        T.Check(button.GetComponentsInChildren<Text>(true).Any(t => t.text == "MENU" && t.gameObject.activeInHierarchy), "it does not say MENU");
    }

    [Test]
    static void AW04_TheStatBarsAreRedEvenInAnOldScene()
    {
        Room.Build(mobile: false);
        WeaponCard card = Sim.FindAll<WeaponCard>().First(c => c.speedBar != null);
        card.speedBar.color = new Color(0.25f, 0.9f, 1f); // what a scene built before the change holds
        card.Refresh();
        Warm(card.speedBar.color, "speed bar");
        Warm(card.powerBar.color, "power bar");
    }

    [Test]
    static void AW05_TheCardStripsAndTitleLineFollowInAnOldScene()
    {
        Room.Build(mobile: false);
        WeaponMenu menu = Sim.FindAll<WeaponMenu>().First();
        WeaponCard card = menu.cards.First(c => c != null && c.transform.Find("Group Strip") != null);
        Image strip = card.transform.Find("Group Strip").GetComponent<Image>();
        Image line = menu.panel.transform.Find("Title Accent").GetComponent<Image>();
        strip.color = line.color = new Color(1f, 0.3f, 0.45f);
        menu.Open();
        Warm(strip.color, "card strip");
        Warm(line.color, "title line");
    }
}
