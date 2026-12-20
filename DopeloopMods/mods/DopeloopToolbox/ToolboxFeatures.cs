using System;
using System.Collections.Generic;
using System.Globalization;
using Il2Cpp;
using Il2CppProgression;
using MelonLoader;
using UnityEngine;

namespace DopeloopToolbox
{
    public sealed partial class ToolboxMod
    {
        private const int ItemsPerPage = 11;

        // -------------------------------------------------------------------
        // Shared helpers
        // -------------------------------------------------------------------

        private static string FormatMoney(int cents)
        {
            double value = Math.Abs((double)cents) / 100.0;
            return (cents < 0 ? "-$" : "$") + value.ToString("N2", CultureInfo.InvariantCulture);
        }

        private static bool IsMercenaryName(string firstName)
        {
            return !string.IsNullOrEmpty(firstName) &&
                   firstName.StartsWith(MercenaryMarker, StringComparison.Ordinal);
        }

        private static Plot FindTargetPlot()
        {
            try
            {
                Plot selected = Plots_Coordinator.GetPlotByPlotNumber(UIVariablesContainer.PlotNumberSelected);
                if (IsPlotUsable(selected)) return selected;

                var plots = Plots_Coordinator.PurchasedPlots;
                if (plots != null)
                {
                    for (int i = 0; i < plots.Count; i++)
                    {
                        if (IsPlotUsable(plots[i])) return plots[i];
                    }
                }
            }
            catch
            {
            }
            return null;
        }

        private static bool IsPlotUsable(Plot plot)
        {
            return plot != null && plot.Purchased && plot.PlotFacilityLogistics != null &&
                   plot.WorkerSpawningPosition != null;
        }

        private static string StaffName(EmployeeType type)
        {
            switch (type)
            {
                case EmployeeType.Worker: return "工人";
                case EmployeeType.Guard: return "守卫";
                case EmployeeType.Engineer: return "工程师";
                case EmployeeType.Cleaner: return "清洁工";
                default: return "员工";
            }
        }

        private static int GetHireCost(EmployeeType type)
        {
            switch (type)
            {
                case EmployeeType.Worker: return BalancingData.WorkerHireCost;
                case EmployeeType.Guard: return BalancingData.GuardHireCost;
                case EmployeeType.Engineer: return BalancingData.EngineerHireCost;
                case EmployeeType.Cleaner: return BalancingData.CleanerHireCost;
                default: return 0;
            }
        }

        private static void ForEachEmployee(Action<CharacterEmployee> action)
        {
            var plots = Plots_Coordinator.PurchasedPlots;
            if (plots == null) return;

            for (int p = 0; p < plots.Count; p++)
            {
                Plot plot = plots[p];
                if (plot == null || plot.PlotFacilityLogistics == null) continue;
                CharacterLogistics logistics = plot.PlotFacilityLogistics.CharacterLogistics;
                if (logistics == null || logistics.EmployeesByType == null) continue;

                for (int t = 0; t < StaffTypes.Length; t++)
                {
                    EmployeeType type = StaffTypes[t];
                    Il2CppSystem.Collections.Generic.List<CharacterEmployee> staff;
                    if (!logistics.EmployeesByType.TryGetValue(type, out staff) || staff == null) continue;
                    for (int j = 0; j < staff.Count; j++)
                    {
                        CharacterEmployee employee = staff[j];
                        if (employee == null || employee.IsDead || employee.isFired) continue;
                        action(employee);
                    }
                }
            }
        }

        // -------------------------------------------------------------------
        // State refresh
        // -------------------------------------------------------------------

        private void RefreshState()
        {
            try
            {
                _balanceCents = BankManager.BankBalance;
            }
            catch
            {
                _balanceCents = 0;
            }

            foreach (EmployeeType type in StaffTypes)
            {
                try
                {
                    _hireCosts[(int)type] = GetHireCost(type);
                }
                catch
                {
                    _hireCosts[(int)type] = 0;
                }
            }

            RefreshEmployeeState();
            RefreshAttackState();
        }

        private void RefreshEmployeeState()
        {
            _hasPlot = false;
            _plotNumber = 0;
            _employeeTotal = 0;
            _maxEmployees = 0;
            _mercenaryCount = 0;
            Array.Clear(_typeCounts, 0, _typeCounts.Length);
            Array.Clear(_fireableCounts, 0, _fireableCounts.Length);

            try
            {
                Plot plot = FindTargetPlot();
                if (plot == null) return;

                _hasPlot = true;
                _plotNumber = plot.PlotNumber;
                _maxEmployees = plot.MaxEmployees;
                CharacterLogistics logistics = plot.PlotFacilityLogistics.CharacterLogistics;
                if (logistics == null) return;

                _employeeTotal = logistics.GetAllEmployeesHired();
                var byType = logistics.EmployeesByType;
                if (byType == null) return;

                foreach (EmployeeType type in StaffTypes)
                {
                    Il2CppSystem.Collections.Generic.List<CharacterEmployee> staff;
                    if (!byType.TryGetValue(type, out staff) || staff == null) continue;
                    int count = 0;
                    for (int i = 0; i < staff.Count; i++)
                    {
                        CharacterEmployee employee = staff[i];
                        if (employee == null || employee.IsDead || employee.isFired) continue;
                        count++;
                        if (type == EmployeeType.Guard && IsMercenaryName(employee.FirstName)) _mercenaryCount++;
                    }
                    _typeCounts[(int)type] = count;
                    _fireableCounts[(int)type] = type == EmployeeType.Guard ? count - _mercenaryCount : count;
                }
            }
            catch (Exception ex)
            {
                MelonLogger.Error("Failed to refresh employee state: " + ex.Message);
            }
        }

        private void RefreshAttackState()
        {
            _attackGroups = 0;
            _attackAlive = 0;
            _attackTotal = 0;
            try
            {
                AttackerSpawningController controller = AttackerSpawningController.Instance;
                if (controller == null || controller.attackCoordinators == null) return;

                var coordinators = controller.attackCoordinators;
                _attackGroups = coordinators.Count;
                for (int i = 0; i < coordinators.Count; i++)
                {
                    AttackCoordinator coordinator = coordinators[i];
                    if (coordinator == null || coordinator.attackers == null) continue;
                    var attackers = coordinator.attackers;
                    for (int j = 0; j < attackers.Count; j++)
                    {
                        CharacterAttacker attacker = attackers[j];
                        if (attacker == null) continue;
                        _attackTotal++;
                        if (!attacker.IsDead) _attackAlive++;
                    }
                }
            }
            catch
            {
                // The controller may not exist while a save is loading.
            }
        }

        // -------------------------------------------------------------------
        // Time-independent production boost
        // -------------------------------------------------------------------

        private void ApplyProductionBoost(float value)
        {
            ForEachEmployee(employee =>
            {
                try
                {
                    CharacterSystems systems = employee.CharacterSystems;
                    if (systems != null) systems.ApplianceSpeedModifier = value;
                }
                catch
                {
                }
            });
        }

        // -------------------------------------------------------------------
        // Batch maintenance
        // -------------------------------------------------------------------

        private void RepairAllAppliances()
        {
            int devices = 0;
            int fires = 0;
            try
            {
                var plots = Plots_Coordinator.PurchasedPlots;
                if (plots != null)
                {
                    for (int i = 0; i < plots.Count; i++)
                    {
                        Plot plot = plots[i];
                        if (plot == null || !plot.Purchased || plot.PlotFacilityLogistics == null) continue;
                        ApplianceLogistics applianceLogistics = plot.PlotFacilityLogistics.ApplianceLogistics;
                        if (applianceLogistics == null || applianceLogistics.Appliances == null) continue;
                        foreach (var pair in applianceLogistics.Appliances)
                        {
                            Appliance appliance = pair.Value;
                            if (appliance == null) continue;
                            try
                            {
                                appliance.ResetBrokenState();
                                devices++;
                            }
                            catch
                            {
                            }
                        }
                    }
                }

                var fireList = UnityEngine.Object.FindObjectsOfType<FireController>();
                if (fireList != null)
                {
                    for (int i = 0; i < fireList.Length; i++)
                    {
                        FireController fire = fireList[i];
                        if (fire == null) continue;
                        try
                        {
                            if (fire.isActive)
                            {
                                fire.StopFire();
                                fires++;
                            }
                        }
                        catch
                        {
                        }
                    }
                }

                RefreshState();
                SetStatus("已修复 " + devices + " 台设备，扑灭 " + fires + " 处火情。");
            }
            catch (Exception ex)
            {
                SetStatus("批量修复失败: " + ex.Message, true);
            }
        }

        private void RefillAllEmployeeNeeds()
        {
            int count = 0;
            try
            {
                ForEachEmployee(employee =>
                {
                    try
                    {
                        CharacterNeeds needs = employee.CharacterNeeds;
                        if (needs == null) return;
                        needs.SetNeedsToMaximum();
                        count++;
                    }
                    catch
                    {
                    }
                });
                SetStatus("已补满 " + count + " 名员工的生理需求。");
            }
            catch (Exception ex)
            {
                SetStatus("补满员工需求失败: " + ex.Message, true);
            }
        }

        private void AcceptAllProductQualities()
        {
            int count = 0;
            try
            {
                var plots = Plots_Coordinator.PurchasedPlots;
                if (plots != null)
                {
                    for (int i = 0; i < plots.Count; i++)
                    {
                        Plot plot = plots[i];
                        if (plot == null || !plot.Purchased || plot.PlotFacilityLogistics == null) continue;
                        ApplianceLogistics applianceLogistics = plot.PlotFacilityLogistics.ApplianceLogistics;
                        if (applianceLogistics == null || applianceLogistics.Appliances == null) continue;
                        foreach (var pair in applianceLogistics.Appliances)
                        {
                            Appliance appliance = pair.Value;
                            if (appliance == null) continue;
                            try
                            {
                                ApplianceQualityController quality = appliance.ApplianceQualityController;
                                if (quality == null) continue;
                                quality.SelectAllProducts();
                                count++;
                            }
                            catch
                            {
                            }
                        }
                    }
                }
                SetStatus("已让 " + count + " 台设备接受全部品质的商品。");
            }
            catch (Exception ex)
            {
                SetStatus("批量接受品质失败: " + ex.Message, true);
            }
        }

        // -------------------------------------------------------------------
        // Batch staff actions
        // -------------------------------------------------------------------

        private void HireEmployees(EmployeeType type, int requested)
        {
            try
            {
                Plot plot = FindTargetPlot();
                if (plot == null)
                {
                    SetStatus("未找到可雇佣的已购地块。", true);
                    return;
                }

                int cost = GetHireCost(type);
                int hired = 0;
                string failure = null;
                int guard = 0;
                while (requested < 0 || hired < requested)
                {
                    if (++guard > 500)
                    {
                        failure = "超过安全循环次数";
                        break;
                    }

                    int total = plot.PlotFacilityLogistics.CharacterLogistics.GetAllEmployeesHired();
                    if (total >= plot.MaxEmployees)
                    {
                        failure = "已达到雇员上限";
                        break;
                    }
                    if (BankManager.BankBalance < cost)
                    {
                        failure = "余额不足，需要 " + FormatMoney(cost);
                        break;
                    }

                    plot.HireEmployee(type);
                    int after = plot.PlotFacilityLogistics.CharacterLogistics.GetAllEmployeesHired();
                    if (after <= total)
                    {
                        failure = "游戏没有接受这次雇佣";
                        break;
                    }
                    hired++;
                    MelonLogger.Msg("Hired " + StaffName(type) + "; employees now " + after + "/" + plot.MaxEmployees +
                                    ", balanceCents=" + BankManager.BankBalance);
                }

                RefreshState();
                if (hired > 0)
                {
                    string msg = "已雇佣 " + hired + " 名" + StaffName(type) + "，花费 " + FormatMoney(hired * cost);
                    if (!string.IsNullOrEmpty(failure)) msg += "；后续未继续: " + failure;
                    SetStatus(msg, !string.IsNullOrEmpty(failure));
                }
                else
                {
                    SetStatus("未雇佣员工: " + (failure ?? "条件不满足"), true);
                }
            }
            catch (Exception ex)
            {
                SetStatus("批量雇佣失败: " + ex.Message, true);
                MelonLogger.Error("HireEmployees failed: " + ex);
            }
        }

        private void FireEmployees(EmployeeType type)
        {
            try
            {
                Plot plot = FindTargetPlot();
                if (plot == null)
                {
                    SetStatus("未找到可操作的已购地块。", true);
                    return;
                }

                List<CharacterEmployee> targets = new List<CharacterEmployee>();
                CharacterLogistics logistics = plot.PlotFacilityLogistics.CharacterLogistics;
                if (logistics != null && logistics.EmployeesByType != null)
                {
                    Il2CppSystem.Collections.Generic.List<CharacterEmployee> staff;
                    if (logistics.EmployeesByType.TryGetValue(type, out staff) && staff != null)
                    {
                        for (int i = 0; i < staff.Count; i++)
                        {
                            CharacterEmployee employee = staff[i];
                            if (employee == null || employee.IsDead || employee.isFired) continue;
                            if (type == EmployeeType.Guard && IsMercenaryName(employee.FirstName)) continue;
                            targets.Add(employee);
                        }
                    }
                }

                int fired = 0;
                int failed = 0;
                foreach (CharacterEmployee employee in targets)
                {
                    try
                    {
                        employee.Fire();
                        if (employee.isFired) fired++;
                        else failed++;
                    }
                    catch
                    {
                        failed++;
                    }
                }

                RefreshState();
                if (fired > 0)
                {
                    string msg = "已解雇 " + fired + " 名" + StaffName(type);
                    if (failed > 0) msg += "，另有 " + failed + " 名未被解雇（袭击中或游戏拒绝）";
                    SetStatus(msg + "。", failed > 0);
                }
                else
                {
                    SetStatus(failed > 0
                        ? "未解雇员工：游戏当前拒绝解雇（袭击中可能无法解雇）。"
                        : "没有可解雇的" + StaffName(type) + "。", true);
                }
            }
            catch (Exception ex)
            {
                SetStatus("批量解雇失败: " + ex.Message, true);
                MelonLogger.Error("FireEmployees failed: " + ex);
            }
        }

        private void ApplyAllDaySchedule()
        {
            try
            {
                var schedules = LogisticsScheduleManager.LogisticsSchedules;
                if (schedules == null)
                {
                    SetStatus("无法读取游戏日程列表。", true);
                    return;
                }

                const string scheduleName = "全天工作 (Toolbox)";
                LogisticsSchedule target = null;
                for (int i = 0; i < schedules.Count; i++)
                {
                    LogisticsSchedule schedule = schedules[i];
                    if (schedule != null && schedule.ScheduleName == scheduleName)
                    {
                        target = schedule;
                        break;
                    }
                }

                bool created = false;
                if (target == null)
                {
                    if (schedules.Count > 0 && schedules[0] != null)
                        target = new LogisticsSchedule(schedules[0]);
                    else
                        target = new LogisticsSchedule();

                    if (target.scheduleHours == null || target.scheduleHours.Length < 24)
                        target.scheduleHours = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<ScheduleHour>(24);
                    target.ScheduleName = scheduleName;
                    for (int i = 0; i < 24; i++) target.scheduleHours[i] = ScheduleHour.Work;
                    LogisticsScheduleManager.AddSchedule(target);
                    created = true;
                }
                else
                {
                    for (int i = 0; i < 24 && i < target.scheduleHours.Length; i++)
                        target.scheduleHours[i] = ScheduleHour.Work;
                }

                var currentSchedules = LogisticsScheduleManager.LogisticsSchedules;
                int index = -1;
                for (int i = 0; i < currentSchedules.Count; i++)
                {
                    LogisticsSchedule schedule = currentSchedules[i];
                    if (schedule == target || (schedule != null && schedule.ScheduleName == scheduleName))
                    {
                        index = i;
                        break;
                    }
                }
                if (index < 0)
                {
                    SetStatus("已创建日程，但无法在列表中找到它。", true);
                    return;
                }

                int assigned = 0;
                int woken = 0;
                ForEachEmployee(employee =>
                {
                    try
                    {
                        employee.ScheduleNumber = index;
                        assigned++;
                        if (employee.IsSleeping)
                        {
                            employee.Wake();
                            woken++;
                        }
                    }
                    catch
                    {
                    }
                });

                SetStatus("已" + (created ? "创建" : "复用") + "日程「" + scheduleName + "」(#" + index + ")，" +
                          assigned + " 名员工改为全天工作，唤醒 " + woken + " 人。");
            }
            catch (Exception ex)
            {
                SetStatus("自动排班失败: " + ex.Message, true);
                MelonLogger.Error("ApplyAllDaySchedule failed: " + ex);
            }
        }

#if TOOLBOX_TEST
        private void LogProductionBoostForTesting(float value)
        {
            int matched = 0;
            int total = 0;
            ForEachEmployee(employee =>
            {
                total++;
                try
                {
                    if (employee.CharacterSystems != null &&
                        Math.Abs(employee.CharacterSystems.ApplianceSpeedModifier - value) < 0.001f) matched++;
                }
                catch
                {
                }
            });
            MelonLogger.Msg("TEST production boost field: " + matched + "/" + total + " employees at " + value);
        }

        private void SpawnTestAttackForTesting()
        {
            try
            {
                AttackerGroups groups = AttackerGroups.Instance;
                AttackerGroup group = groups.GetAttackerGroup("TutorialAttacker");
                if (group == null)
                {
                    var names = groups.GetAttackerGroupNames();
                    if (names != null && names.Length > 0) group = groups.GetAttackerGroup(names[0]);
                    MelonLogger.Msg("TEST fallback attacker group chosen; names count=" + (names == null ? -1 : names.Length));
                }
                if (group == null)
                {
                    MelonLogger.Msg("TEST no attacker group found");
                    return;
                }

                AttackerSpawningSpecification specification = new AttackerSpawningSpecification(group, 2, 0.25f);
                AttackerSpawningController.Instance.SpawnAttack(group, specification);
                MelonLogger.Msg("TEST spawned attack with group " + group.name + ", strength=0.25");
            }
            catch (Exception ex)
            {
                MelonLogger.Error("TEST spawn attack failed: " + ex);
            }
        }
#endif

        // -------------------------------------------------------------------
        // Attack actions
        // -------------------------------------------------------------------

        private int KillAllAttackers()
        {
            int killed = 0;
            try
            {
                AttackerSpawningController controller = AttackerSpawningController.Instance;
                if (controller == null || controller.attackCoordinators == null) return 0;

                List<CharacterAttacker> targets = new List<CharacterAttacker>();
                var coordinators = controller.attackCoordinators;
                for (int i = 0; i < coordinators.Count; i++)
                {
                    AttackCoordinator coordinator = coordinators[i];
                    if (coordinator == null || coordinator.attackers == null) continue;
                    var attackers = coordinator.attackers;
                    for (int j = 0; j < attackers.Count; j++)
                    {
                        CharacterAttacker attacker = attackers[j];
                        if (attacker != null && !attacker.IsDead) targets.Add(attacker);
                    }
                }

                foreach (CharacterAttacker attacker in targets)
                {
                    try
                    {
                        if (attacker.IsDead) continue;
                        attacker.KillCharacter();
                        killed++;
                    }
                    catch (Exception ex)
                    {
                        MelonLogger.Error("Kill attacker failed: " + ex.Message);
                    }
                }
            }
            catch (Exception ex)
            {
                MelonLogger.Error("KillAllAttackers failed: " + ex.Message);
            }
            return killed;
        }

        // -------------------------------------------------------------------
        // Tab: item encyclopedia
        // -------------------------------------------------------------------

        private void DrawWikiTab(Rect a)
        {
            float x = a.x;
            float y = a.y;
            float w = a.width;

            if (!_itemsLoaded) LoadItemCatalog();

            GUI.Label(new Rect(x, y, 260f, 30f), "装备图鉴", _sectionStyle);
            GUI.Label(new Rect(x + w - 450f, y + 2f, 450f, 28f),
                _items == null ? "" : "来自当前游戏版本的全部装备目录", _bodyRightStyle);

            GUI.Label(new Rect(x, y + 36f, 56f, 30f), "搜索", _bodyStyle);
            string newSearch = GUI.TextField(new Rect(x + 62f, y + 36f, w - 286f, 32f), _itemSearch ?? "", _textFieldStyle);
            if (newSearch != _itemSearch)
            {
                _itemSearch = newSearch ?? "";
                _itemPage = 0;
                RebuildFilteredItems();
            }
            GUI.Label(new Rect(x + w - 206f, y + 36f, 206f, 30f),
                _items == null ? "" : "匹配 " + _filteredItems.Count + " / " + _items.Count, _bodyRightStyle);

            string[] filterLabels = { "全部", "头部", "身体", "手部", "脚部" };
            int[] filterValues = { -1, 0, 1, 2, 3 };
            float fw = 78f;
            for (int i = 0; i < filterLabels.Length; i++)
            {
                bool active = _itemFilter == filterValues[i];
                if (GUI.Button(new Rect(x + i * (fw + 6f), y + 76f, fw, 30f), filterLabels[i],
                        active ? _selectedButtonStyle : _smallButtonStyle))
                {
                    _itemFilter = filterValues[i];
                    _itemPage = 0;
                    RebuildFilteredItems();
                }
            }

            float colName = x;
            float colSlot = x + 326f;
            float colStrength = x + 418f;
            float colCost = x + 520f;
            float colPrefab = x + 628f;
            GUI.Label(new Rect(colName, y + 112f, 300f, 24f), "名称", _noteSmallStyle);
            GUI.Label(new Rect(colSlot, y + 112f, 80f, 24f), "部位", _noteSmallStyle);
            GUI.Label(new Rect(colStrength, y + 112f, 90f, 24f), "强度", _noteSmallStyle);
            GUI.Label(new Rect(colCost, y + 112f, 100f, 24f), "目录价", _noteSmallStyle);
            GUI.Label(new Rect(colPrefab, y + 112f, 240f, 24f), "Prefab", _noteSmallStyle);

            if (!string.IsNullOrEmpty(_itemLoadError))
            {
                GUI.Label(new Rect(x, y + 156f, w, 40f), "装备目录读取失败: " + _itemLoadError, _bodyStyle);
                return;
            }

            float rowsTop = y + 140f;
            const float rowHeight = 27f;
            int start = _itemPage * ItemsPerPage;
            for (int i = 0; i < ItemsPerPage; i++)
            {
                int index = start + i;
                if (index >= _filteredItems.Count) break;
                ItemInfo item = _filteredItems[index];
                float ry = rowsTop + i * rowHeight;
                if ((i & 1) == 0) GUI.DrawTexture(new Rect(x, ry, w, rowHeight), _rowAltTexture);

                GUI.Label(new Rect(colName, ry, 320f, rowHeight), item.Name ?? "", _cellStyle);
                GUI.Label(new Rect(colSlot, ry, 84f, rowHeight), SlotName(item.Attach), _cellStyle);
                GUI.Label(new Rect(colStrength, ry, 92f, rowHeight), item.Strength.ToString("0.###", CultureInfo.InvariantCulture), _cellStyle);
                GUI.Label(new Rect(colCost, ry, 104f, rowHeight), FormatMoney(item.CostCents), _cellStyle);
                GUI.Label(new Rect(colPrefab, ry, 224f, rowHeight), item.Prefab ?? "", _cellDimStyle);
            }

            float footY = y + 448f;
            GUI.Label(new Rect(x, footY, 520f, 30f),
                _filteredItems.Count == 0 ? "没有匹配的装备" : "第 " + (_itemPage + 1) + " / " + _lastItemTotalPages + " 页  ·  共 " + _filteredItems.Count + " 件",
                _bodyStyle);
            GUI.enabled = _itemPage > 0;
            if (GUI.Button(new Rect(x + w - 254f, footY, 112f, 30f), "上一页", _smallButtonStyle))
            {
                _itemPage--;
            }
            GUI.enabled = _itemPage < _lastItemTotalPages - 1;
            if (GUI.Button(new Rect(x + w - 132f, footY, 112f, 30f), "下一页", _smallButtonStyle))
            {
                _itemPage++;
            }
            GUI.enabled = true;

            GUI.Label(new Rect(x, y + 484f, w, 24f),
                "雇佣价参考：工人 " + FormatMoney(_hireCosts[(int)EmployeeType.Worker]) +
                "  ·  守卫 " + FormatMoney(_hireCosts[(int)EmployeeType.Guard]) +
                "  ·  工程师 " + FormatMoney(_hireCosts[(int)EmployeeType.Engineer]) +
                "  ·  清洁工 " + FormatMoney(_hireCosts[(int)EmployeeType.Cleaner]) +
                "       （装备强度来自游戏目录，价格为目录售价）", _noteSmallStyle);
        }

        private void LoadItemCatalog()
        {
            _itemsLoaded = true;
            _itemLoadError = null;
            _items = new List<ItemInfo>();
            try
            {
                CharacterItemsList catalog = Singleton<CharacterItemsList>.Instance;
                if (catalog == null || catalog.prefabNameToCharacterItem == null)
                {
                    _itemLoadError = "找不到游戏装备目录";
                    RebuildFilteredItems();
                    return;
                }

                foreach (var pair in catalog.prefabNameToCharacterItem)
                {
                    CharacterItem item = pair.Value;
                    if (item == null) continue;
                    string name = item.gameName;
                    if (string.IsNullOrEmpty(name)) name = pair.Key;

                    int cost = 0;
                    try { cost = (int)Math.Round(item.cost); } catch { }
                    float strength = 0f;
                    try { strength = item.GetStrength(); } catch { }
                    _items.Add(new ItemInfo(pair.Key, name, cost, (int)item.characterItemAttachType, strength));
                }

                _items.Sort((left, right) =>
                {
                    int rank = SlotRank(left.Attach).CompareTo(SlotRank(right.Attach));
                    if (rank != 0) return rank;
                    int strength = right.Strength.CompareTo(left.Strength);
                    if (strength != 0) return strength;
                    return string.Compare(left.Name, right.Name, StringComparison.Ordinal);
                });
                if (_items.Count == 0) _itemLoadError = "装备目录为空";
            }
            catch (Exception ex)
            {
                _itemLoadError = ex.Message;
                MelonLogger.Error("LoadItemCatalog failed: " + ex);
            }
            RebuildFilteredItems();
        }

        private void RebuildFilteredItems()
        {
            _filteredItems.Clear();
            if (_items != null)
            {
                string search = (_itemSearch ?? "").Trim();
                foreach (ItemInfo item in _items)
                {
                    if (_itemFilter >= 0 && item.Attach != _itemFilter) continue;
                    if (search.Length > 0 &&
                        (item.Name ?? "").IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0 &&
                        (item.Prefab ?? "").IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    _filteredItems.Add(item);
                }
            }
            _lastItemTotalPages = Math.Max(1, (_filteredItems.Count + ItemsPerPage - 1) / ItemsPerPage);
            if (_itemPage >= _lastItemTotalPages) _itemPage = _lastItemTotalPages - 1;
            if (_itemPage < 0) _itemPage = 0;
        }

        private static int SlotRank(int attach)
        {
            switch (attach)
            {
                case 2: return 0; // Hands / weapons first
                case 0: return 1;
                case 1: return 2;
                case 3: return 3;
                default: return 4;
            }
        }

        private static string SlotName(int attach)
        {
            switch (attach)
            {
                case 0: return "头部";
                case 1: return "身体";
                case 2: return "手部";
                case 3: return "脚部";
                default: return "其他";
            }
        }

        // -------------------------------------------------------------------
        // Tab: graphics and performance
        // -------------------------------------------------------------------

        private void DrawGraphicsTab(Rect a)
        {
            float x = a.x;
            float w = a.width;

            string[] qualityNames;
            int currentQuality = 0;
            try
            {
                qualityNames = QualitySettings.names ?? new string[0];
                currentQuality = QualitySettings.GetQualityLevel();
            }
            catch
            {
                qualityNames = new string[0];
            }

            float y = a.y;
            GUI.Label(new Rect(x, y, w, 30f), "画质等级", _sectionStyle);
            if (qualityNames.Length == 0)
            {
                GUI.Label(new Rect(x, y + 36f, w, 28f), "无法读取画质等级列表", _noteStyle);
            }
            else
            {
                const int perRow = 5;
                float qw = (w - 8f * (perRow - 1)) / perRow;
                for (int i = 0; i < qualityNames.Length; i++)
                {
                    int col = i % perRow;
                    int row = i / perRow;
                    if (GUI.Button(new Rect(x + col * (qw + 8f), y + 38f + row * 44f, qw, 38f),
                            qualityNames[i], i == currentQuality ? _selectedButtonStyle : _buttonStyle))
                    {
                        try
                        {
                            QualitySettings.SetQualityLevel(i, true);
                            SetStatus("画质等级已设为: " + qualityNames[i]);
                        }
                        catch (Exception ex)
                        {
                            SetStatus("设置画质等级失败: " + ex.Message, true);
                        }
                    }
                }
                int rows = (qualityNames.Length + perRow - 1) / perRow;
                y += 38f + rows * 44f + 12f;
            }

            GUI.Label(new Rect(x, y, w, 30f), "帧率上限", _sectionStyle);
            int currentFps = Application.targetFrameRate;
            string[] fpsLabels = { "30", "60", "90", "120", "144", "不限" };
            int[] fpsValues = { 30, 60, 90, 120, 144, -1 };
            float fw = (w - 5f * 8f) / 6f;
            for (int i = 0; i < fpsLabels.Length; i++)
            {
                bool active = currentFps == fpsValues[i];
                if (GUI.Button(new Rect(x + i * (fw + 8f), y + 34f, fw, 38f), fpsLabels[i],
                        active ? _selectedButtonStyle : _buttonStyle))
                {
                    Application.targetFrameRate = fpsValues[i];
                    SetStatus(fpsValues[i] < 0 ? "帧率上限：不限" : "帧率上限已设为 " + fpsValues[i] + " FPS");
                }
            }
            y += 82f;

            GUI.Label(new Rect(x, y, w, 30f), "垂直同步（VSync）", _sectionStyle);
            int vsync = QualitySettings.vSyncCount;
            if (GUI.Button(new Rect(x, y + 34f, 160f, 36f), "开启", vsync > 0 ? _selectedButtonStyle : _buttonStyle))
            {
                QualitySettings.vSyncCount = 1;
                SetStatus("垂直同步已开启。");
            }
            if (GUI.Button(new Rect(x + 168f, y + 34f, 160f, 36f), "关闭", vsync == 0 ? _selectedButtonStyle : _buttonStyle))
            {
                QualitySettings.vSyncCount = 0;
                SetStatus("垂直同步已关闭。");
            }
            GUI.Label(new Rect(x + 348f, y + 36f, w - 348f, 32f), "当前: " + (vsync > 0 ? "开启" : "关闭"), _bodyStyle);
            y += 84f;

            GUI.Label(new Rect(x, y, w, 30f), "抗锯齿（MSAA）", _sectionStyle);
            int currentAA = QualitySettings.antiAliasing;
            string[] aaLabels = { "关闭", "2x", "4x", "8x" };
            int[] aaValues = { 0, 2, 4, 8 };
            float aw = 124f;
            for (int i = 0; i < aaLabels.Length; i++)
            {
                bool active = currentAA == aaValues[i];
                if (GUI.Button(new Rect(x + i * (aw + 8f), y + 34f, aw, 36f), aaLabels[i],
                        active ? _selectedButtonStyle : _buttonStyle))
                {
                    QualitySettings.antiAliasing = aaValues[i];
                    SetStatus("抗锯齿已设为: " + aaLabels[i]);
                }
            }
            y += 88f;

            GUI.Label(new Rect(x, y, w, 50f),
                "这里是运行时快捷设置，立即生效，退出游戏后会恢复游戏自己的设置；游戏内设置面板也可能覆盖这些值。\n" +
                "垂直同步开启时，帧率上限可能不生效；如果画面卡顿，可先试 60 FPS、关闭 VSync 或降低画质等级。", _noteStyle);
        }

        // -------------------------------------------------------------------
        // Tab: money cheats
        // -------------------------------------------------------------------

        private void DrawCheatsTab(Rect a)
        {
            float x = a.x;
            float y = a.y;
            float w = a.width;

            GUI.Label(new Rect(x, y, w, 30f), "金钱修改", _sectionStyle);
            GUI.Label(new Rect(x, y + 34f, w, 36f), "银行余额: " + FormatMoney(_balanceCents), _countStyle);

            GUI.Label(new Rect(x, y + 86f, w, 26f), "金额（美元）", _bodyStyle);
            _moneyInput = GUI.TextField(new Rect(x, y + 114f, 250f, 34f), _moneyInput ?? "", _textFieldStyle);

            float quickX = x + 270f;
            float quickW = (w - 270f - 16f) / 3f;
            if (GUI.Button(new Rect(quickX, y + 114f, quickW, 34f), "快捷加 $1,000", _smallButtonStyle))
            {
                AddMoneyCents(100000);
            }
            if (GUI.Button(new Rect(quickX + quickW + 8f, y + 114f, quickW, 34f), "快捷加 $10,000", _smallButtonStyle))
            {
                AddMoneyCents(1000000);
            }
            if (GUI.Button(new Rect(quickX + 2f * (quickW + 8f), y + 114f, quickW, 34f), "快捷加 $100,000", _smallButtonStyle))
            {
                AddMoneyCents(10000000);
            }

            float bw = (w - 3f * 8f) / 4f;
            if (GUI.Button(new Rect(x, y + 162f, bw, 42f), "加钱", _buttonStyle))
            {
                ApplyMoneyFromInput(1);
            }
            if (GUI.Button(new Rect(x + bw + 8f, y + 162f, bw, 42f), "减钱", _buttonStyle))
            {
                ApplyMoneyFromInput(-1);
            }
            if (GUI.Button(new Rect(x + 2f * (bw + 8f), y + 162f, bw, 42f), "设为余额", _buttonStyle))
            {
                ApplyMoneyFromInput(0);
            }
            if (GUI.Button(new Rect(x + 3f * (bw + 8f), y + 162f, bw, 42f), "清零", _dangerStyle))
            {
                try
                {
                    int balance = BankManager.BankBalance;
                    if (balance != 0) BankManager.AdjustBankBalance(-balance);
                    RefreshState();
                    SetStatus("银行余额已清零。");
                }
                catch (Exception ex)
                {
                    SetStatus("清零失败: " + ex.Message, true);
                }
            }

            GUI.Label(new Rect(x, y + 212f, w, 48f),
                "金额单位是美元，支持小数（例如 1234.56）。加钱、减钱、设为余额或清零会立即改变银行余额；保存游戏后写入存档。\n" +
                "银行余额在游戏内部以分为单位存储，本面板会自动换算。", _noteStyle);

            DrawDivider(x, y + 264f, w);

            GUI.Label(new Rect(x, y + 280f, w, 30f), "快捷重置", _sectionStyle);
            if (GUI.Button(new Rect(x, y + 316f, 540f, 42f), "游戏速度 1x  ·  关闭生产加速  ·  关闭自动击退", _buttonStyle))
            {
                try
                {
                    TimeManager.TimeMultiplier = 1f;
                }
                catch
                {
                }
                _productionBoost = 1f;
                ApplyProductionBoost(1f);
                _autoRepel = false;
                RefreshState();
                SetStatus("已重置：游戏速度 1x、生产加速器关闭、自动击退关闭。");
            }
            GUI.Label(new Rect(x, y + 364f, w, 26f),
                "只重置以上三项运行开关，不会撤销已修改的金钱、已雇佣/解雇的员工或排班。", _noteStyle);

            GUI.Label(new Rect(x, y + 414f, w, 48f),
                "这个窗口就是游戏内修改器菜单：上面的「时间/速度」「批量经营」「批量员工」「袭击管理」「数据百科」「画质性能」分页\n" +
                "以及本页的资金修改全部可用。修改前建议用 F8 存档 Mod 备份当前进度。", _noteStyle);
        }

        private bool TryReadDollarInput(out long cents)
        {
            cents = 0;
            string text = (_moneyInput ?? "").Trim();
            if (text.Length == 0)
            {
                SetStatus("请输入金额。", true);
                return false;
            }
            if (text.StartsWith("$", StringComparison.Ordinal)) text = text.Substring(1).Trim();
            double dollars;
            if (!double.TryParse(text, NumberStyles.Float | NumberStyles.AllowThousands,
                    CultureInfo.InvariantCulture, out dollars) || double.IsNaN(dollars) || double.IsInfinity(dollars))
            {
                SetStatus("金额格式不正确，请输入例如 1000 或 12.5。", true);
                return false;
            }
            if (dollars < 0)
            {
                SetStatus("金额不能为负数；减钱请用「减钱」按钮。", true);
                return false;
            }
            double rawCents = Math.Round(dollars * 100.0, MidpointRounding.AwayFromZero);
            if (rawCents > int.MaxValue)
            {
                SetStatus("金额过大（最多约 $21,474,836.47）。", true);
                return false;
            }
            cents = (long)rawCents;
            return true;
        }

        private void ApplyMoneyFromInput(int mode)
        {
            long cents;
            if (!TryReadDollarInput(out cents)) return;
            try
            {
                int balance = BankManager.BankBalance;
                if (mode == 0)
                {
                    if (cents > int.MaxValue) cents = int.MaxValue;
                    int target = (int)cents;
                    if (target != balance) BankManager.AdjustBankBalance(target - balance);
                    RefreshState();
                    SetStatus("银行余额已设为 " + FormatMoney(target) + "。");
                }
                else if (mode > 0)
                {
                    if (cents > int.MaxValue - balance)
                    {
                        SetStatus("加钱后会超出银行余额上限。", true);
                        return;
                    }
                    BankManager.AdjustBankBalance((int)cents);
                    RefreshState();
                    SetStatus("银行余额已增加 " + FormatMoney((int)cents) + "。");
                }
                else
                {
                    if (cents > balance)
                    {
                        SetStatus("余额不足，无法减去 " + FormatMoney((int)cents) + "。", true);
                        return;
                    }
                    BankManager.AdjustBankBalance(-(int)cents);
                    RefreshState();
                    SetStatus("银行余额已减少 " + FormatMoney((int)cents) + "。");
                }
            }
            catch (Exception ex)
            {
                SetStatus("修改余额失败: " + ex.Message, true);
            }
        }

        private void AddMoneyCents(int cents)
        {
            try
            {
                int balance = BankManager.BankBalance;
                if (cents > int.MaxValue - balance)
                {
                    SetStatus("加钱后会超出银行余额上限。", true);
                    return;
                }
                BankManager.AdjustBankBalance(cents);
                RefreshState();
                SetStatus("银行余额已增加 " + FormatMoney(cents) + "。");
            }
            catch (Exception ex)
            {
                SetStatus("加钱失败: " + ex.Message, true);
            }
        }
    }
}
