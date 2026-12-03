using System.Collections;
using System.Collections.Generic;
using Core.Combat;
using Core.Crisis;
using Core.Setup;
using Core.Simulation;
using Presentation.Config;
using Presentation.Hud;
using Presentation.Map;
using UnityEngine;

namespace Presentation
{
    public class GameBootstrap : MonoBehaviour
    {
        [SerializeField] private HudController _hud;
        [SerializeField] private MapInputController _mapInput;
        [SerializeField] private Camera _mapCamera;
        [SerializeField] private ProvinceView _provincePrefab;
        [SerializeField] private Transform _mapRoot;
        [SerializeField] private bool _crisisEnabled = true;

        [Tooltip("Terrain tile per province, indexed by province id.")] [SerializeField]
        private Sprite[] _terrainTiles;

        [Header("Impassable Terrain")]
        [SerializeField] private Texture2D _interiorImpassableTexture;
        [SerializeField] private Texture2D _outerImpassableTexture;

        private ProvinceMapPresenter _mapPresenter;

        /// <summary>
        /// Builds the board in steps, yielding a frame between the heavy ones so the
        /// loading screen can show progress instead of freezing.
        /// </summary>
        private IEnumerator Start()
        {
            LoadingScreen.SetProgress(0.75f, "Generating the continent...");
            yield return null;

            var configAsset = Resources.Load<GameBalanceConfigAsset>("Config/GameBalanceConfig");
            var config = configAsset != null ? configAsset.ToCoreConfig() : GameBalanceConfig.Default;

            var preset = GameLaunchSettings.PendingPreset;
            if (preset != null)
            {
                var (ap, vp) = GameLaunchSettings.GetSpeedValues(preset.Speed);
                config = config.WithSpeed(ap, vp);
            }

            var rulesets = new Dictionary<FactionType, IFactionRuleset>
            {
                { FactionType.Militants, new MilitantRuleset() },
                { FactionType.Zealots, new ZealotRuleset() },
                { FactionType.Guerrillas, new GuerrillaRuleset() },
                { FactionType.Guilds, new GuildRuleset() }
            };

            var diceRoller = new SystemRandomDiceRoller();
            var combatService = new RootCombatService(diceRoller);
            var crisisDirector = new CrisisDirector(rulesets, config);

            var players = preset != null
                ? ContinentalMapBuilder.CreatePlayers(preset.PlayerFactions, config)
                : ContinentalMapBuilder.CreatePlayers(config);
            var mapRng = preset != null ? new System.Random(preset.MapSeed) : null;
            var generatedMap = ContinentalMapBuilder.GenerateRandomMap21(mapRng);

            LoadingScreen.SetProgress(0.82f, "Placing provinces...");
            yield return null;
            var views = SpawnContinentalViews(generatedMap);

            var session = new GameSession(
                combatService, crisisDirector, rulesets, diceRoller,
                players, ContinentalMapBuilder.BuildProvinces(generatedMap.Seeds, players),
                _crisisEnabled, config, generatedMap.EdgeProvinceIds, SetupPhase.MilitantCapital);
            var interaction = new HudInteraction(session);

            var edgeTarget = _mapRoot != null ? _mapRoot.gameObject : gameObject;
            var edgeRenderer = edgeTarget.GetComponent<MapEdgeRenderer>() ?? edgeTarget.AddComponent<MapEdgeRenderer>();
            edgeRenderer.BuildEdges(session.Provinces, views);

            var movementAnimator = edgeTarget.GetComponent<UnitMovementAnimator>()
                                   ?? edgeTarget.AddComponent<UnitMovementAnimator>();
            movementAnimator.Initialize(session, edgeRenderer);

            LoadingScreen.SetProgress(0.9f, "Painting terrain...");
            yield return null;

            var impassableRenderer = edgeTarget.GetComponent<MapImpassableRenderer>()
                                     ?? edgeTarget.AddComponent<MapImpassableRenderer>();
            if (_interiorImpassableTexture != null || _outerImpassableTexture != null)
            {
                impassableRenderer.ConfigureTextures(_interiorImpassableTexture, _outerImpassableTexture);
            }

            impassableRenderer.Build(generatedMap.Seeds, generatedMap.Positions, _terrainTiles);

            _hud.Initialize(session, interaction, crisisDirector);
            _mapPresenter = new ProvinceMapPresenter(session, interaction, views, impassableRenderer);

            var cameraFramer = GetComponent<CameraFramer>() ?? gameObject.AddComponent<CameraFramer>();
            cameraFramer.SetPointerOverUiCheck(_hud.IsPointerOverUi);
            cameraFramer.SetInputBlockedCheck(() => _hud.IsInputBlocked);
            cameraFramer.Frame(_mapCamera, views);

            _mapInput.Initialize(interaction, _hud, _mapCamera, cameraFramer);
            LoadingScreen.Hide();
        }

        private ProvinceView[] SpawnContinentalViews(GeneratedMap generatedMap)
        {
            var seeds = generatedMap.Seeds;
            var parent = _mapRoot != null ? _mapRoot : transform;
            var positions = MapLayout.ToUnityPositions(generatedMap.Positions);
            var views = new ProvinceView[seeds.Length];

            for (int i = 0; i < seeds.Length; i++)
            {
                var view = Instantiate(_provincePrefab, parent);
                view.name = $"Province_{i}";
                view.transform.localPosition = new Vector3(positions[i].x, positions[i].y, 0f);
                view.ConfigureFromSeed(seeds[i]);
                view.SetTerrain(_terrainTiles != null && i < _terrainTiles.Length ? _terrainTiles[i] : null);
                views[i] = view;
            }

            return views;
        }

        private void OnDestroy()
        {
            _mapPresenter?.Dispose();
        }
    }
}