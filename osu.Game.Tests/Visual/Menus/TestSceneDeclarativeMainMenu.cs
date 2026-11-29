// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Declarative;
using osu.Framework.Graphics.Declarative.DevTools;
using osu.Framework.Graphics.Declarative.Primitives;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.Visualisation;
using osu.Game.Database;
using osu.Game.Screens.Menu;
using osu.Game.Screens.Menu.Declarative;
using osu.Game.Skinning;
using osuTK.Input;

namespace osu.Game.Tests.Visual.Menus
{
    /// <summary>
    /// Visual &amp; headless verification for the Declarative Razor + Custom-Component-Aware CSS Main Menu,
    /// folder-backed declarative skins inside <c>&lt;game-data&gt;/skins/</c> selected via <see cref="SkinManager"/>,
    /// zero-refresh CSS hot-reload, state-preserving Razor component refresh, and DrawVisualiser DOM info.
    /// </summary>
    public partial class TestSceneDeclarativeMainMenu : OsuManualInputManagerTestScene
    {
        [Resolved]
        private SkinManager skinManager { get; set; } = null!;

        private DeclarativeMainMenuHost host = null!;
        private Live<SkinInfo> demoSkinInfo = null!;
        private bool soloTriggered;
        private bool settingsTriggered;
        private bool beatmapListingTriggered;
        private bool editBeatmapTriggered;
        private bool exitTriggered;
        private bool playlistsTriggered;

        [SetUp]
        public void SetUp() => Schedule(() =>
        {
            soloTriggered = false;
            settingsTriggered = false;
            beatmapListingTriggered = false;
            editBeatmapTriggered = false;
            exitTriggered = false;
            playlistsTriggered = false;

            DeclarativeDevMode.IsEnabled = true;

            ensureTestDemoSkinInstalled();
            demoSkinInfo = skinManager.FindDeclarativeSkin("demo-skin")!;
            skinManager.CurrentSkinInfo.Value = demoSkinInfo;

            Child = host = new DeclarativeMainMenuHost
            {
                ReturnToTopOnIdle = false,
                OnSolo = () => soloTriggered = true,
                OnSettings = () => settingsTriggered = true,
                OnBeatmapListing = () => beatmapListingTriggered = true,
                OnEditBeatmap = () => editBeatmapTriggered = true,
                OnExit = _ => exitTriggered = true,
                OnPlaylists = () => playlistsTriggered = true,
            };
        });

        private void ensureTestDemoSkinInstalled()
        {
            string root = Path.Combine(skinManager.DeclarativeSkinsStorage.GetFullPath(string.Empty), "demo-skin");
            if (File.Exists(Path.Combine(root, "skin.json")))
                return;

            Directory.CreateDirectory(Path.Combine(root, "styles"));
            Directory.CreateDirectory(Path.Combine(root, "components"));
            Directory.CreateDirectory(Path.Combine(root, "extensions"));
            Directory.CreateDirectory(Path.Combine(root, "patches"));

            File.WriteAllText(Path.Combine(root, "skin.json"), @"{
  ""name"": ""Demo Skin (Torii Neon Glass)"",
  ""author"": ""Torii"",
  ""version"": ""1.0.0"",
  ""enabled"": true
}");

            File.WriteAllText(Path.Combine(root, "styles", "theme.css"), @"
MainMenuView::part(bar-bg) {
    backdrop-filter: blur(5);
}
MenuButton::part(accent-bar) {
    width: 6px;
    height: 100%;
    color: var(--btn-accent);
}
MenuButton::part(skin-badge) {
    color: #4ef2d2;
    font-size: 10px;
}
CookieLogo::part(skin-halo) {
    width: 104%;
    height: 104%;
}
");

            File.WriteAllText(Path.Combine(root, "components", "MenuButton.razor"), @"
@inherits MenuButtonBase
<host override=""MenuButton"" id=""@Id"" disabled=""@Disabled"" variant=""@VariantName"" state=""@StateName"" settled=""@(Settled ? ""true"" : ""false"")""
      wedge=""@Wedge"" style=""--btn-accent: @Accent"">
    <container part=""bg"" onclick=""@HandleClick"" onhover=""@HandleHover"">
        <box part=""fill"" />
        <box part=""accent-bar"" />
        <box part=""hover-layer"" capture=""@CaptureHoverLayer"" />
    </container>
    <container part=""content"">
        <span part=""label"">@Label</span>
        <icon part=""icon"" glyph=""@DeclarativeValue.Of(Icon)"" capture=""@CaptureIcon"" />
    </container>
</host>
");

            File.WriteAllText(Path.Combine(root, "extensions", "SkinBackdropRibbon.razor"), @"
<host insert=""inside-before"" selector=""MainMenuView::part(parallax-stage)"">
    <box part=""ribbon-glow"" />
</host>
");

            File.WriteAllText(Path.Combine(root, "extensions", "MenuStatusPill.razor"), @"
@implements IDisposable
<host insert=""outside-after"" selector=""MainMenuView::part(bar)"">
    <span part=""pill-text"">DEMO SKIN · @Controller.State</span>
</host>
@code {
    [Inject] private DeclarativeMenuController Controller { get; set; } = null!;
    protected override void OnInitialized() => Controller.ViewDataChanged += onChanged;
    private void onChanged() => _ = InvokeAsync(StateHasChanged);
    public void Dispose() => Controller.ViewDataChanged -= onChanged;
}
");

            File.WriteAllText(Path.Combine(root, "patches", "MainMenuPatches.razor"), @"
<skin-insert selector='MenuButton[variant=""play""]::part(content)' position=""inside-after"">
    <span part=""skin-badge"">READY</span>
</skin-insert>
<skin-insert selector=""CookieLogo::part(emblem)"" position=""outside-before"">
    <box part=""skin-halo"" />
</skin-insert>
<skin-remove selector=""CookieLogo::part(triangles)"" />
<skin-remove selector=""ReturnToLogoOnIdle"" />
<skin-remove selector=""MenuButton#exit"" />
<skin-set selector=""MenuButton#edit"" Label=""Create your own"" />
<skin-set selector=""MenuButton#playlists"" Disabled=""true"" Icon=""FontAwesome.Solid.Lock"" />
");

            skinManager.RefreshDeclarativeSkins();
        }

        [Test]
        public void TestMainMenuNavigationAndCookieLogo()
        {
            AddUntilStep("wait for MainMenuView mounted", () => findNode("MainMenuView") != null);
            AddUntilStep("wait for CookieLogo mounted", () => findNode("CookieLogo") != null);
            AddAssert("MainMenuView exposes DOM info to DrawVisualiser (Ctrl+F1)", () =>
            {
                var mainMenu = findNode("MainMenuView")!;
                var domInfo = mainMenu.Drawable as IHasDeclarativeDomInfo;
                return domInfo != null
                       && domInfo.DomDisplayLabel?.Contains("MainMenuView") == true
                       && domInfo.GetDomInspectorSections().Any(s => s.Section.StartsWith("COMPUTED CSS"));
            });
            AddAssert("starts in Initial state", () => host.State == ButtonSystemState.Initial);
            AddAssert("no MenuButtons expanded in Initial state", () => countExpanded() == 0);

            AddStep("press P to expand menu", () => InputManager.Key(Key.P));
            AddUntilStep("state is TopLevel with buttons", () => host.State == ButtonSystemState.TopLevel && countExpanded() >= 4);

            AddStep("press P to enter Play submenu", () => InputManager.Key(Key.P));
            AddUntilStep("state is Play with Solo/Multi/Playlists", () => host.State == ButtonSystemState.Play && countExpanded() >= 4);

            AddStep("press P to trigger Solo", () => InputManager.Key(Key.P));
            AddAssert("OnSolo invoked", () => soloTriggered);

            // Like the original, Settings only exists at the top level (it explodes away in submenus).
            AddStep("press O in Play submenu does nothing", () => InputManager.Key(Key.O));
            AddAssert("OnSettings not invoked from Play", () => !settingsTriggered);
            AddStep("back to TopLevel", () => host.State = ButtonSystemState.TopLevel);
            AddStep("press O to trigger Settings", () => InputManager.Key(Key.O));
            AddAssert("OnSettings invoked", () => settingsTriggered);

            AddStep("switch to Edit submenu", () => host.State = ButtonSystemState.Edit);
            AddUntilStep("Edit buttons rendered", () => countExpanded() >= 5);
            AddStep("press B to trigger Beatmap Editor", () => InputManager.Key(Key.B));
            AddAssert("OnEditBeatmap invoked", () => editBeatmapTriggered);

            AddStep("return to TopLevel & trigger Browse", () =>
            {
                host.State = ButtonSystemState.TopLevel;
            });
            AddUntilStep("TopLevel rendered", () => host.State == ButtonSystemState.TopLevel);
            AddStep("press B to trigger Beatmap Listing", () => InputManager.Key(Key.B));
            AddAssert("OnBeatmapListing invoked", () => beatmapListingTriggered);
        }

        [Test]
        public void TestCssHotReloadWithoutRefreshingComponents()
        {
            int cookieNodeIdBefore = 0;
            Drawable? cookieDrawableBefore = null;
            string? originalBarWidth = null;
            string extraStylesheet = Path.Combine(skinManager.DeclarativeSkinsStorage.GetFullPath(string.Empty), "demo-skin", "styles", "hot-reload-test.css");

            AddUntilStep("wait for initial demo-skin load", () => host.InitialSkinLoadTask?.IsCompleted == true && findNode("CookieLogo") != null);
            AddStep("expand menu to TopLevel", () => host.State = ButtonSystemState.TopLevel);
            AddUntilStep("wait for MenuButtons", () => countExpanded() >= 4);

            AddStep("capture CookieLogo NodeId and Drawable instance", () =>
            {
                var logo = findNode("CookieLogo")!;
                cookieNodeIdBefore = logo.NodeId;
                cookieDrawableBefore = logo.Drawable;
                originalBarWidth = findNodeByPart("bar")!.ComputedDeclarations.GetValueOrDefault("width");
            });

            AddStep("add a skin stylesheet & hot-reload CSS", () =>
            {
                File.WriteAllText(extraStylesheet, "MainMenuView::part(bar) { width: 310px; }");
                host.HotReloadSession!.ReloadCssFromSourceOrEmbedded();
            });
            AddUntilStep("new rule applied", () => findNodeByPart("bar")?.ComputedDeclarations.GetValueOrDefault("width") == "310px");
            AddAssert("no CSS error", () => host.HotReloadSession!.LastError, () => Is.Null);

            AddAssert("CookieLogo was NOT recreated (no refresh!)", () =>
            {
                var logo = findNode("CookieLogo")!;
                return logo.NodeId == cookieNodeIdBefore && ReferenceEquals(logo.Drawable, cookieDrawableBefore);
            });

            AddStep("remove the stylesheet & hot-reload CSS", () =>
            {
                File.Delete(extraStylesheet);
                host.HotReloadSession!.ReloadCssFromSourceOrEmbedded();
            });
            AddUntilStep("bar width restored", () => findNodeByPart("bar")?.ComputedDeclarations.GetValueOrDefault("width") == originalBarWidth);
            AddAssert("CookieLogo still the same instance", () => ReferenceEquals(findNode("CookieLogo")!.Drawable, cookieDrawableBefore));
        }

        [Test]
        public void TestComponentHotReloadPreservesMenuState()
        {
            int oldRootId = 0;

            AddUntilStep("wait for initial demo-skin load", () => host.InitialSkinLoadTask?.IsCompleted == true && findNode("MainMenuView") != null);
            AddStep("navigate to Play state", () => host.State = ButtonSystemState.Play);
            AddUntilStep("wait for Play buttons", () => countExpanded() >= 4);

            AddStep("record root node ID and reload component", () =>
            {
                oldRootId = findNode("MainMenuView")!.NodeId;
                host.RootContainer!.ReloadRootComponent(typeof(MainMenuView));
            });

            AddUntilStep("new MainMenuView mounted with fresh NodeId", () =>
            {
                var current = findNode("MainMenuView");
                return current != null && current.NodeId != oldRootId;
            });

            AddAssert("menu state preserved as Play across component refresh", () => host.State == ButtonSystemState.Play);
            AddUntilStep("Play MenuButtons re-rendered", () => countExpanded() >= 4);
        }

        [Test]
        public void TestRazorHotReloadCompileFromSourceDisk()
        {
            int oldRootId = 0;

            AddUntilStep("wait for initial demo-skin load", () => host.InitialSkinLoadTask?.IsCompleted == true && findNode("MainMenuView") != null);
            AddStep("navigate to Edit state", () => host.State = ButtonSystemState.Edit);
            AddUntilStep("wait for Edit buttons", () => countExpanded() >= 5);

            AddStep("trigger live .razor compile & reload from disk", () =>
            {
                oldRootId = findNode("MainMenuView")!.NodeId;
                host.HotReloadSession!.TriggerRazorReload();
            });

            AddUntilStep("wait for hot-reloaded .razor assembly mounted", () =>
            {
                if (!string.IsNullOrEmpty(host.HotReloadSession!.LastError))
                    Assert.Fail($"Razor hot-reload failed: {host.HotReloadSession.LastError}");

                var current = findNode("MainMenuView");
                return host.HotReloadSession.ComponentReloadCount >= 1
                       && current != null
                       && current.NodeId != oldRootId;
            });

            AddAssert("Edit state preserved across real .razor hot-reload", () => host.State == ButtonSystemState.Edit);
            AddUntilStep("Edit MenuButtons re-rendered from hot-reloaded assembly", () => countExpanded() >= 5);
        }

        [Test]
        public void TestDemoSkinAutoLoadedWithAllCapabilities()
        {
            AddAssert("demo-skin appears in SkinManager.GetAllUsableSkins()", () =>
                skinManager.GetAllUsableSkins().Any(s => s.ID == demoSkinInfo.ID && s.Value.Name == "Demo Skin (Torii Neon Glass)"));

            AddUntilStep("wait for demo-skin auto-loaded", () =>
            {
                if (!string.IsNullOrEmpty(host.HotReloadSession?.LastError))
                    Assert.Fail($"Skin load error: {host.HotReloadSession.LastError}");

                return host.InitialSkinLoadTask?.IsCompleted == true
                       && host.HotReloadSession!.SkinReloadCount >= 1
                       && host.HotReloadSession.IsSkinEnabled
                       && findNode("SkinBackdropRibbon") != null;
            });

            AddStep("expand menu to TopLevel", () => host.State = ButtonSystemState.TopLevel);
            AddUntilStep("wait for overridden MenuButtons & MenuStatusPill", () =>
                countExpanded() >= 4 && findNode("MenuStatusPill") != null);

            // 1. Style edits from demo-skin/styles/theme.css
            AddAssert("skin stylesheet loaded", () =>
                host.RootContainer!.CssEngine.Stylesheets.Any(s => s.SourceName == "skin/styles/theme.css"));
            AddAssert("skin edited bar-bg backdrop-filter to blur(5)", () =>
            {
                var barBg = findNodeByPart("bar-bg");
                return barBg != null && barBg.ComputedDeclarations.TryGetValue("backdrop-filter", out string? bf) && bf == "blur(5)";
            });

            // 2. Component override: MenuButton replaced with demo-skin/components/MenuButton.razor
            AddAssert("MenuButton nodes marked IsSkinOverride and render accent-bar", () =>
            {
                var buttons = allNodes(host.RootContainer!.RootNode!).Where(n => n.TagName == "MenuButton").ToList();
                return buttons.Count >= 4
                       && buttons.All(b => b.IsSkinOverride)
                       && buttons.All(b => allNodes(b).Any(c => c.PartName == "accent-bar"));
            });

            // 3a. Extend: inside-before (SkinBackdropRibbon is first child of parallax-stage)
            AddAssert("inside-before: SkinBackdropRibbon is first child of parallax-stage", () =>
            {
                var stage = findNodeByPart("parallax-stage");
                return stage != null
                       && stage.Children.Count > 0
                       && stage.Children[0].TagName == "SkinBackdropRibbon"
                       && stage.Children[0].SkinExtensionOrigin == "inside-before";
            });

            // 3b. Extend: inside-after (skin-badge is last child of MenuButton[variant=play]::part(content))
            AddAssert("inside-after: skin-badge is last child of Play button content", () =>
            {
                var playBtn = allNodes(host.RootContainer!.RootNode!)
                    .FirstOrDefault(n => n.TagName == "MenuButton" && n.Attributes.TryGetValue("variant", out string? v) && v == "play");
                var content = playBtn != null ? allNodes(playBtn).FirstOrDefault(n => n.PartName == "content") : null;
                return content != null
                       && content.Children.Count > 0
                       && content.Children[^1].PartName == "skin-badge"
                       && content.Children[^1].TextContent == "READY"
                       && content.Children[^1].SkinExtensionOrigin == "inside-after";
            });

            // 3b'. Remove behaviour: the idle-collapse component is switched off by a <skin-remove> patch
            AddAssert("remove: ReturnToLogoOnIdle disabled by skin patch", () =>
            {
                var idle = findNode("ReturnToLogoOnIdle");
                return idle != null && idle.IsRemovedBySkin;
            });

            // 3b''. Remove one specific button by id: it disappears and its shortcut (Q) stops working.
            AddAssert("remove: MenuButton#exit removed by skin patch", () =>
            {
                var exit = allNodes(host.RootContainer!.RootNode!)
                    .FirstOrDefault(n => n.TagName == "MenuButton" && n.Attributes.TryGetValue("id", out string? id) && id == "exit");
                return exit != null && exit.IsRemovedBySkin && exit.Drawable.Parent == null;
            });
            AddStep("press Q", () => InputManager.Key(Key.Q));
            AddAssert("removed Exit button's shortcut does nothing", () => !exitTriggered);

            // 3b-3. Change parameters of one specific button.
            AddUntilStep("set: Edit button label changed", () => buttonNode("edit") is { } edit
                                                                && allNodes(edit).Any(n => n.PartName == "label" && n.TextContent == "Create your own"));
            AddStep("enter Play", () => host.State = ButtonSystemState.Play);
            AddUntilStep("Play buttons shown", () => buttonNode("playlists")?.Attributes.GetValueOrDefault("state") == "expanded");
            AddAssert("set: Playlists disabled (:disabled) with lock icon", () =>
            {
                var node = buttonNode("playlists")!;
                return node.PseudoStates.HasFlag(StylePseudoState.Disabled)
                       && ((MenuButtonBase)node.ComponentInstance!).Icon.Equals(FontAwesome.Solid.Lock);
            });
            AddStep("press L", () => InputManager.Key(Key.L));
            AddAssert("disabled Playlists shortcut does nothing", () => !playlistsTriggered);
            AddStep("back to TopLevel", () => host.State = ButtonSystemState.TopLevel);
            AddUntilStep("label change survives the view re-rendering", () => host.State == ButtonSystemState.TopLevel
                && buttonNode("edit")?.Attributes.GetValueOrDefault("state") == "expanded"
                && allNodes(buttonNode("edit")!).Any(n => n.PartName == "label" && n.TextContent == "Create your own"));

            // 3c. Extend: outside-before (skin-halo immediately precedes emblem inside the logo's beat container)
            AddAssert("outside-before: skin-halo sits right before CookieLogo::part(emblem)", () =>
            {
                var wrapper = findNodeByPart("beat");
                var emblem = findNodeByPart("emblem");
                var halo = findNodeByPart("skin-halo");
                if (wrapper == null || emblem == null || halo == null) return false;
                int haloIdx = wrapper.Children.IndexOf(halo);
                int emblemIdx = wrapper.Children.IndexOf(emblem);
                return haloIdx >= 0 && emblemIdx == haloIdx + 1 && halo.SkinExtensionOrigin == "outside-before";
            });

            // 3d. Extend: outside-after (MenuStatusPill immediately follows bar inside parallax-stage)
            AddAssert("outside-after: MenuStatusPill sits right after MainMenuView::part(bar)", () =>
            {
                var stage = findNodeByPart("parallax-stage");
                var bar = findNodeByPart("bar");
                var pill = findNode("MenuStatusPill");
                if (stage == null || bar == null || pill == null) return false;
                int barIdx = stage.Children.IndexOf(bar);
                int pillIdx = stage.Children.IndexOf(pill);
                return barIdx >= 0 && pillIdx == barIdx + 1 && pill.SkinExtensionOrigin == "outside-after";
            });

            // 4. Remove: CookieLogo::part(triangles) removed cleanly by skin
            AddAssert("remove: CookieLogo::part(triangles) is detached & marked IsRemovedBySkin", () =>
            {
                var triangles = findNodeByPart("triangles");
                return triangles != null && triangles.IsRemovedBySkin && triangles.Drawable.Parent == null;
            });

            // Verify collapse & re-expand cleanly removes/re-mounts outside-after MenuStatusPill without duplicates or Razor render exceptions!
            string? renderError = null;
            AddStep("hook renderer exceptions and collapse back to Initial", () =>
            {
                host.RootContainer!.ErrorOccurred += err =>
                {
                    if (!string.IsNullOrEmpty(err))
                        renderError = err;
                };
                host.State = ButtonSystemState.Initial;
            });
            AddUntilStep("collapsed to Initial", () => host.State == ButtonSystemState.Initial && countExpanded() == 0);
            AddAssert("no Razor render error on collapse", () => renderError, () => Is.Null);
            AddStep("click CookieLogo to re-expand to TopLevel", () =>
            {
                // The logo's circle (not the whole host) is the interactive element, like OsuLogo.
                var circle = findNodeByPart("circle")!;
                ((IDeclarativeDrawable)circle.Drawable).OnClickAction?.Invoke();
            });
            AddUntilStep("exactly one MenuStatusPill re-mounted", () => host.State == ButtonSystemState.TopLevel && countNodes("MenuStatusPill") == 1);
            AddAssert("no Razor render error on click re-expand", () => renderError, () => Is.Null);

            // Verify switching SkinManager to regular TrianglesSkin cleanly restores default menu,
            // and switching back to demo-skin re-applies it!
            AddStep("switch SkinManager to default TrianglesSkin", () =>
            {
                var triangles = skinManager.GetAllUsableSkins().First(s => s.ID == SkinInfo.TRIANGLES_SKIN);
                skinManager.CurrentSkinInfo.Value = triangles;
            });
            AddUntilStep("default menu restored when regular skin selected", () =>
            {
                var buttons = allNodes(host.RootContainer!.RootNode!).Where(n => n.TagName == "MenuButton").ToList();
                var triangles = findNodeByPart("triangles");
                return buttons.Count >= 4
                       && buttons.All(b => !b.IsSkinOverride)
                       && findNode("SkinBackdropRibbon") == null
                       && findNode("MenuStatusPill") == null
                       && triangles != null && !triangles.IsRemovedBySkin && triangles.Drawable.Parent != null;
            });

            AddStep("switch SkinManager back to demo-skin", () => skinManager.CurrentSkinInfo.Value = demoSkinInfo);
            AddUntilStep("demo-skin re-applied cleanly via SkinManager", () =>
                findNode("SkinBackdropRibbon") != null
                && findNode("MenuStatusPill") != null
                && allNodes(host.RootContainer!.RootNode!).Any(n => n.TagName == "MenuButton" && n.IsSkinOverride));
        }

        [Test]
        public void TestDemoSkinHotReloadInSkinDevMode()
        {
            int pillNodeIdBefore = 0;
            Drawable? pillDrawableBefore = null;
            int rootIdBeforeSkinReload = 0;
            int skinReloadsBefore = 0;

            AddUntilStep("wait for demo-skin auto-loaded", () =>
                host.InitialSkinLoadTask?.IsCompleted == true
                && host.HotReloadSession!.SkinReloadCount >= 1
                && findNode("SkinBackdropRibbon") != null);

            AddStep("navigate to Play state", () => host.State = ButtonSystemState.Play);
            AddUntilStep("wait for Play MenuButtons & MenuStatusPill", () =>
                countExpanded() >= 4 && findNode("MenuStatusPill") != null);

            // 1. Live skin CSS hot-reload WITHOUT recreating components
            AddStep("capture MenuStatusPill and hot-reload CSS", () =>
            {
                var pill = findNode("MenuStatusPill")!;
                pillNodeIdBefore = pill.NodeId;
                pillDrawableBefore = pill.Drawable;
                host.HotReloadSession!.ReloadCssFromSourceOrEmbedded();
            });
            AddAssert("skin CSS hot-reload kept MenuStatusPill instance intact (no refresh)", () =>
            {
                var pill = findNode("MenuStatusPill")!;
                return pill.NodeId == pillNodeIdBefore && ReferenceEquals(pill.Drawable, pillDrawableBefore);
            });

            // 2. Live skin .razor recompile & refresh preserving menu state
            AddStep("trigger full skin .razor hot-reload from disk", () =>
            {
                rootIdBeforeSkinReload = findNode("MainMenuView")!.NodeId;
                skinReloadsBefore = host.HotReloadSession!.SkinReloadCount;
                host.HotReloadSession.TriggerSkinReload();
            });

            AddUntilStep("wait for skin recompile & refresh", () =>
            {
                if (!string.IsNullOrEmpty(host.HotReloadSession!.LastError))
                    Assert.Fail($"Skin hot-reload failed: {host.HotReloadSession.LastError}");

                var current = findNode("MainMenuView");
                return host.HotReloadSession.SkinReloadCount > skinReloadsBefore
                       && current != null
                       && current.NodeId != rootIdBeforeSkinReload
                       && findNode("MenuStatusPill") != null;
            });

            AddAssert("Play state preserved across skin .razor hot-reload", () => host.State == ButtonSystemState.Play);
            AddAssert("MenuButton override still active after skin reload", () =>
                allNodes(host.RootContainer!.RootNode!).Any(n => n.TagName == "MenuButton" && n.IsSkinOverride));
        }

        private DeclarativeNode? findNode(string tagName)
        {
            if (host.RootContainer?.RootNode == null) return null;
            return allNodes(host.RootContainer.RootNode).FirstOrDefault(n => n.TagName == tagName);
        }

        private DeclarativeNode? findNodeByPart(string partName)
        {
            if (host.RootContainer?.RootNode == null) return null;
            return allNodes(host.RootContainer.RootNode).FirstOrDefault(n => n.PartName == partName);
        }

        /// <summary>
        /// Buttons are always mounted (like the original ButtonSystem); count the ones currently expanded.
        /// </summary>
        private DeclarativeNode? buttonNode(string id)
            => host.RootContainer?.RootNode == null
                ? null
                : allNodes(host.RootContainer.RootNode).FirstOrDefault(n => n.TagName == "MenuButton" && n.Attributes.TryGetValue("id", out string? v) && v == id);

        private int countExpanded()
            => host.RootContainer?.RootNode == null
                ? 0
                : allNodes(host.RootContainer.RootNode).Count(n => n.TagName == "MenuButton"
                                                                   && n.Attributes.TryGetValue("state", out string? st) && st == "expanded");

        private int countNodes(string tagName)
        {
            if (host.RootContainer?.RootNode == null) return 0;
            return allNodes(host.RootContainer.RootNode).Count(n => n.TagName == tagName);
        }

        private static IEnumerable<DeclarativeNode> allNodes(DeclarativeNode root)
        {
            yield return root;
            foreach (var child in root.Children)
            {
                foreach (var desc in allNodes(child))
                    yield return desc;
            }
        }
    }
}
