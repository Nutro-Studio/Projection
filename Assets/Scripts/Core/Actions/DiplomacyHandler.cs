using System.Collections.Generic;
using Core.Board;
using Core.Combat;
using Core.Crisis;
using Core.Simulation;

namespace Core.Actions
{
    internal sealed class DiplomacyHandler
    {
        private readonly GameSessionState _state;

        public DiplomacyHandler(GameSessionState state)
        {
            _state = state;
        }

        public ActionResult DeclareWar(int targetPlayerId)
        {
            var check = ValidateTarget(targetPlayerId, out var target);
            if (check != ActionResult.Ok) return check;

            int actorId = _state.CurrentPlayer.PlayerId;
            var key = GameSessionState.PairKey(actorId, targetPlayerId);
            var war = _state.GetWarRelation(actorId, targetPlayerId);
            if (war.IsAtWar) return ActionResult.AlreadyAtWar;
            if (_state.HasOpenBorders(actorId, targetPlayerId)) return ActionResult.OpenBordersActive;
            if (_state.TurnNumber <= _state.Config.DiplomacyDurationTurns)
            {
                return ActionResult.DiplomacyCooldownActive;
            }
            if (_state.TurnNumber - war.LastTruceTurn < _state.Config.DiplomacyDurationTurns)
            {
                return ActionResult.DiplomacyCooldownActive;
            }

            _state.WarRelations[key] = new WarRelation(true, _state.TurnNumber, war.LastTruceTurn);
            ClearPendingOpenBordersOffers(actorId, targetPlayerId);
            if (target.Faction == FactionType.Guilds)
            {
                ConfiscateGuildAssetsInRealm(actorId, targetPlayerId);
            }

            _state.SpendActionPoint();
            _state.NotifyStateChanged();
            return ActionResult.Ok;
        }

        public ActionResult MakeTruce(int targetPlayerId)
        {
            var check = ValidateTarget(targetPlayerId, out _);
            if (check != ActionResult.Ok) return check;

            int actorId = _state.CurrentPlayer.PlayerId;
            if (_state.TurnNumber <= _state.Config.DiplomacyDurationTurns)
            {
                return ActionResult.DiplomacyCooldownActive;
            }

            var key = GameSessionState.PairKey(actorId, targetPlayerId);
            var war = _state.GetWarRelation(actorId, targetPlayerId);
            if (!war.IsAtWar) return ActionResult.NotAtWar;
            if (_state.TurnNumber - war.StartedTurn < _state.Config.DiplomacyDurationTurns)
            {
                return ActionResult.DiplomacyCooldownActive;
            }

            _state.WarRelations[key] = new WarRelation(false, war.StartedTurn, _state.TurnNumber);
            ExpelMutualMilitary(actorId, targetPlayerId);
            _state.SpendActionPoint();
            _state.NotifyStateChanged();
            return ActionResult.Ok;
        }

        public ActionResult SignOpenBorders(int targetPlayerId)
        {
            var check = ValidateTarget(targetPlayerId, out _);
            if (check != ActionResult.Ok) return check;

            int actorId = _state.CurrentPlayer.PlayerId;
            int minInitialTurn = System.Math.Min(3, _state.Config.DiplomacyDurationTurns);
            if (_state.TurnNumber < minInitialTurn)
            {
                return ActionResult.DiplomacyCooldownActive;
            }

            var key = GameSessionState.PairKey(actorId, targetPlayerId);
            var ob = _state.GetOpenBordersAgreement(actorId, targetPlayerId);
            if (ob.IsActive) return ActionResult.AlreadyOpenBorders;
            if (_state.AreAtWar(actorId, targetPlayerId)) return ActionResult.AlreadyAtWar;
            if (_state.HasEmbargoBetween(actorId, targetPlayerId)) return ActionResult.TargetEmbargoed;
            if (_state.TurnNumber - ob.LastRepealedTurn < _state.Config.DiplomacyDurationTurns)
            {
                return ActionResult.DiplomacyCooldownActive;
            }

            if (_state.PendingOpenBordersOffers.Contains((actorId, targetPlayerId)))
            {
                return ActionResult.AlreadyOpenBorders;
            }

            if (_state.PendingOpenBordersOffers.Remove((targetPlayerId, actorId)))
            {
                _state.OpenBorders[key] = new OpenBordersAgreement(true, _state.TurnNumber, ob.LastRepealedTurn);
            }
            else
            {
                _state.PendingOpenBordersOffers.Add((actorId, targetPlayerId));
            }

            _state.SpendActionPoint();
            _state.NotifyStateChanged();
            return ActionResult.Ok;
        }

        public ActionResult AcceptOpenBorders(int proposerPlayerId)
        {
            var check = ValidateTargetWithoutAp(proposerPlayerId, out _);
            if (check != ActionResult.Ok) return check;

            int actorId = _state.CurrentPlayer.PlayerId;
            if (!_state.PendingOpenBordersOffers.Contains((proposerPlayerId, actorId)))
            {
                return ActionResult.NoOpenBorders;
            }

            var key = GameSessionState.PairKey(actorId, proposerPlayerId);
            var ob = _state.GetOpenBordersAgreement(actorId, proposerPlayerId);
            if (ob.IsActive) return ActionResult.AlreadyOpenBorders;
            if (_state.AreAtWar(actorId, proposerPlayerId)) return ActionResult.AlreadyAtWar;
            if (_state.HasEmbargoBetween(actorId, proposerPlayerId)) return ActionResult.TargetEmbargoed;
            if (_state.TurnNumber - ob.LastRepealedTurn < _state.Config.DiplomacyDurationTurns)
            {
                return ActionResult.DiplomacyCooldownActive;
            }

            _state.PendingOpenBordersOffers.Remove((proposerPlayerId, actorId));
            _state.OpenBorders[key] = new OpenBordersAgreement(true, _state.TurnNumber, ob.LastRepealedTurn);
            _state.NotifyStateChanged();
            return ActionResult.Ok;
        }

        public ActionResult RejectOpenBorders(int proposerPlayerId)
        {
            var check = ValidateTargetWithoutAp(proposerPlayerId, out _);
            if (check != ActionResult.Ok) return check;

            int actorId = _state.CurrentPlayer.PlayerId;
            if (!_state.PendingOpenBordersOffers.Remove((proposerPlayerId, actorId)))
            {
                return ActionResult.NoOpenBorders;
            }

            _state.NotifyStateChanged();
            return ActionResult.Ok;
        }

        public ActionResult RepealOpenBorders(int targetPlayerId)
        {
            var check = ValidateTarget(targetPlayerId, out _);
            if (check != ActionResult.Ok) return check;

            int actorId = _state.CurrentPlayer.PlayerId;
            var key = GameSessionState.PairKey(actorId, targetPlayerId);
            var ob = _state.GetOpenBordersAgreement(actorId, targetPlayerId);
            if (!ob.IsActive) return ActionResult.NoOpenBorders;
            if (_state.TurnNumber - ob.SignedTurn < _state.Config.DiplomacyDurationTurns)
            {
                return ActionResult.DiplomacyCooldownActive;
            }

            _state.OpenBorders[key] = new OpenBordersAgreement(false, ob.SignedTurn, _state.TurnNumber);
            ExpelMutualMilitary(actorId, targetPlayerId);
            _state.SpendActionPoint();
            _state.NotifyStateChanged();
            return ActionResult.Ok;
        }

        public ActionResult DeclareEmbargo(int targetPlayerId)
        {
            var check = ValidateTarget(targetPlayerId, out var target);
            if (check != ActionResult.Ok) return check;

            if (_state.TurnNumber <= _state.Config.DiplomacyDurationTurns)
            {
                return ActionResult.EmbargoTooEarly;
            }

            int actorId = _state.CurrentPlayer.PlayerId;
            if (_state.HasOpenBorders(actorId, targetPlayerId))
            {
                return ActionResult.OpenBordersActive;
            }

            var key = (actorId, targetPlayerId);
            var emb = _state.GetEmbargoAgreement(actorId, targetPlayerId);
            if (emb.IsActive) return ActionResult.AlreadyBuilt;
            if (_state.TurnNumber - emb.LastRepealedTurn < _state.Config.DiplomacyDurationTurns)
            {
                return ActionResult.DiplomacyCooldownActive;
            }

            _state.Embargoes[key] = new EmbargoAgreement(true, _state.TurnNumber, emb.LastRepealedTurn);
            ClearPendingOpenBordersOffers(actorId, targetPlayerId);

            if (target.Faction == FactionType.Guilds)
            {
                ConfiscateGuildAssetsInRealm(actorId, targetPlayerId);
            }

            _state.SpendActionPoint();
            _state.NotifyStateChanged();
            return ActionResult.Ok;
        }

        public ActionResult RepealEmbargo(int targetPlayerId)
        {
            var check = ValidateTarget(targetPlayerId, out _);
            if (check != ActionResult.Ok) return check;

            int actorId = _state.CurrentPlayer.PlayerId;
            var key = (actorId, targetPlayerId);
            var emb = _state.GetEmbargoAgreement(actorId, targetPlayerId);
            if (!emb.IsActive) return ActionResult.NotEmbargoed;
            if (_state.TurnNumber - emb.StartedTurn < _state.Config.DiplomacyDurationTurns)
            {
                return ActionResult.DiplomacyCooldownActive;
            }

            _state.Embargoes[key] = new EmbargoAgreement(false, emb.StartedTurn, _state.TurnNumber);
            _state.SpendActionPoint();
            _state.NotifyStateChanged();
            return ActionResult.Ok;
        }

        private ActionResult ValidateTarget(int targetPlayerId, out PlayerProfile target)
        {
            target = null;
            if (_state.IsGameOver) return ActionResult.GameOver;
            if (_state.CurrentPlayer.ActionPoints <= 0) return ActionResult.NoActionPoints;
            return ValidateTargetWithoutAp(targetPlayerId, out target);
        }

        private ActionResult ValidateTargetWithoutAp(int targetPlayerId, out PlayerProfile target)
        {
            target = null;
            if (_state.IsGameOver) return ActionResult.GameOver;
            if (_state.CurrentPlayer.Faction == FactionType.Guerrillas) return ActionResult.InvalidDiplomacyTarget;
            if (targetPlayerId == _state.CurrentPlayer.PlayerId) return ActionResult.InvalidDiplomacyTarget;

            target = _state.GetPlayer(targetPlayerId);
            if (target == null || target.Faction == FactionType.Guerrillas)
            {
                return ActionResult.InvalidDiplomacyTarget;
            }

            return ActionResult.Ok;
        }

        private void ClearPendingOpenBordersOffers(int playerA, int playerB)
        {
            _state.PendingOpenBordersOffers.Remove((playerA, playerB));
            _state.PendingOpenBordersOffers.Remove((playerB, playerA));
        }

        private void ConfiscateGuildAssetsInRealm(int embargoerId, int guildPlayerId)
        {
            int removedPosts = 0;
            int removedTraders = 0;

            for (int i = 0; i < _state.Provinces.Length; i++)
            {
                var province = _state.Provinces[i];
                if (province.OwnerId != embargoerId) continue;

                bool changed = false;
                var updated = province;

                if (province.HasTradingPostOwnedBy(guildPlayerId))
                {
                    removedPosts++;
                    updated = updated.WithoutTradingPost(guildPlayerId);
                    changed = true;
                }

                var keptUnits = new List<UnitInstance>(province.Units.Count);
                for (int u = 0; u < province.Units.Count; u++)
                {
                    var unit = province.Units[u];
                    if (unit.OwnerPlayerId == guildPlayerId && unit.Type == UnitType.Trader)
                    {
                        removedTraders++;
                        _state.ActiveCaravans.Remove(unit.Id);
                        changed = true;
                        continue;
                    }

                    keptUnits.Add(unit);
                }

                if (changed)
                {
                    _state.SetProvince(updated.WithUnits(keptUnits));
                }
            }

            int totalCost = removedPosts * _state.Config.TradingPostCost
                            + removedTraders * _state.Config.TraderCost;
            int compensation = (totalCost * _state.Config.EmbargoCompensationPercent) / 100;
            if (compensation > 0)
            {
                _state.AddGold(_state.CurrentPlayerIndex, compensation);
            }
        }

        private void ExpelMutualMilitary(int playerA, int playerB)
        {
            ExpelMilitaryFromRealm(playerA, playerB);
            ExpelMilitaryFromRealm(playerB, playerA);
        }

        private void ExpelMilitaryFromRealm(int visitorId, int hostId)
        {
            for (int i = 0; i < _state.Provinces.Length; i++)
            {
                var province = _state.Provinces[i];
                if (province.OwnerId != hostId) continue;

                var kept = new List<UnitInstance>(province.Units.Count);
                var expelled = new List<UnitInstance>();

                for (int u = 0; u < province.Units.Count; u++)
                {
                    var unit = province.Units[u];
                    if (unit.OwnerPlayerId == visitorId && unit.Type == UnitType.RegularMilitary)
                    {
                        expelled.Add(unit);
                    }
                    else
                    {
                        kept.Add(unit);
                    }
                }

                if (expelled.Count == 0) continue;

                _state.SetProvince(province.WithUnits(kept));
                var dest = FindRetreatProvince(province, visitorId);
                if (dest != null)
                {
                    var merged = new List<UnitInstance>(dest.Units.Count + expelled.Count);
                    merged.AddRange(dest.Units);
                    merged.AddRange(expelled);
                    _state.SetProvince(dest.WithUnits(merged));
                }
            }
        }

        private ProvinceState FindRetreatProvince(ProvinceState origin, int playerId)
        {
            var visited = new bool[_state.Provinces.Length];
            var queue = new Queue<int>();
            visited[origin.Id] = true;
            queue.Enqueue(origin.Id);

            while (queue.Count > 0)
            {
                int currentId = queue.Dequeue();
                var neighbours = _state.Provinces[currentId].Neighbours;
                for (int i = 0; i < neighbours.Count; i++)
                {
                    int nId = neighbours[i];
                    if (nId < 0 || nId >= _state.Provinces.Length || visited[nId]) continue;
                    visited[nId] = true;

                    var candidate = _state.Provinces[nId];
                    if (candidate.OwnerId == playerId) return candidate;
                    queue.Enqueue(nId);
                }
            }

            return null;
        }
    }
}
