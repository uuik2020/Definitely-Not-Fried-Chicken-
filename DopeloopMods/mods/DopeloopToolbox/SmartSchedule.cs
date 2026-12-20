using System;
using System.Collections.Generic;
using Il2Cpp;
using MelonLoader;
using UnityEngine;

namespace DopeloopToolbox
{
    public sealed partial class ToolboxMod
    {
        // -------------------------------------------------------------------
        // Smart scheduling (needs-driven)
        // -------------------------------------------------------------------

        private const string SmartWorkScheduleName = "智能工作 (Toolbox)";
        private const string SmartRestScheduleName = "智能恢复 (Toolbox)";

        // Rest time is accumulated in the same units as the game clock
        // (real seconds multiplied by TimeManager.TimeMultiplier), so it
        // scales with the in-game speed controls.
        private const float SmartRestMinutes = 60f;
        private const float SmartRestStartMin = 60f;
        private const float SmartRestStartAverage = 65f;
        private const float SmartEmergencyNeed = 30f;
        private const float SmartRecoveredMin = 80f;

        private sealed class SmartEmployeeState
        {
            public bool Resting;
            public int OriginalSchedule;
            public float RestGameMinutes;
        }

        private sealed class SmartCandidate
        {
            public CharacterEmployee Employee;
            public SmartEmployeeState State;
            public float MinNeed;
            public float AverageNeed;
        }

        private readonly Dictionary<string, SmartEmployeeState> _smartStates =
            new Dictionary<string, SmartEmployeeState>();

        private bool _smartScheduleEnabled;
        private bool _smartResumeChecked;
        private float _smartLastTickAt;
        private int _smartWorkScheduleIndex = -1;
        private int _smartRestScheduleIndex = -1;
        private int _smartRestingCount;
        private int _smartWorkingCount;
        private float _smartLowestNeed = 100f;
        private float _smartAverageNeed = 100f;

        private void ResetSmartScheduleSession()
        {
            _smartStates.Clear();
            _smartScheduleEnabled = false;
            _smartResumeChecked = false;
            _smartLastTickAt = 0f;
            _smartWorkScheduleIndex = -1;
            _smartRestScheduleIndex = -1;
            _smartRestingCount = 0;
            _smartWorkingCount = 0;
            _smartLowestNeed = 100f;
            _smartAverageNeed = 100f;
        }

        private static int FindScheduleIndex(string name)
        {
            try
            {
                var schedules = LogisticsScheduleManager.LogisticsSchedules;
                if (schedules == null) return -1;
                for (int i = 0; i < schedules.Count; i++)
                {
                    LogisticsSchedule schedule = schedules[i];
                    if (schedule != null && schedule.ScheduleName == name) return i;
                }
            }
            catch
            {
            }
            return -1;
        }

        private static bool CreateSchedule(string name, ScheduleHour fillHour, out int index)
        {
            index = -1;
            try
            {
                var schedules = LogisticsScheduleManager.LogisticsSchedules;
                if (schedules == null) return false;

                LogisticsSchedule target;
                if (schedules.Count > 0 && schedules[0] != null)
                    target = new LogisticsSchedule(schedules[0]);
                else
                    target = new LogisticsSchedule();

                if (target.scheduleHours == null || target.scheduleHours.Length < 24)
                    target.scheduleHours = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<ScheduleHour>(24);
                for (int i = 0; i < 24; i++) target.scheduleHours[i] = fillHour;
                target.ScheduleName = name;
                LogisticsScheduleManager.AddSchedule(target);
                index = FindScheduleIndex(name);
                return index >= 0;
            }
            catch (Exception ex)
            {
                MelonLogger.Error("Create smart schedule failed: " + ex);
                return false;
            }
        }

        private bool EnsureSmartSchedules(out int workIndex, out int restIndex)
        {
            workIndex = FindScheduleIndex(SmartWorkScheduleName);
            restIndex = FindScheduleIndex(SmartRestScheduleName);
            try
            {
                if (workIndex < 0)
                {
                    if (!CreateSchedule(SmartWorkScheduleName, ScheduleHour.Work, out workIndex))
                    {
                        restIndex = -1;
                        return false;
                    }
                }
                if (restIndex < 0)
                {
                    if (!CreateSchedule(SmartRestScheduleName, ScheduleHour.Home, out restIndex))
                    {
                        return false;
                    }
                }
                _smartWorkScheduleIndex = workIndex;
                _smartRestScheduleIndex = restIndex;
                return true;
            }
            catch (Exception ex)
            {
                MelonLogger.Error("EnsureSmartSchedules failed: " + ex);
                return false;
            }
        }

        private static string SmartEmployeeName(CharacterEmployee employee)
        {
            if (employee == null) return "?";
            string name = employee.FirstName ?? "";
            if (!string.IsNullOrEmpty(employee.Surname)) name += employee.Surname;
            if (string.IsNullOrEmpty(name)) name = employee.Id ?? "?";
            return name;
        }

        private static string SmartEmployeeKey(CharacterEmployee employee)
        {
            if (employee == null) return "";
            if (!string.IsNullOrEmpty(employee.Id)) return employee.Id;
            return (employee.FirstName ?? "") + "|" + (employee.Surname ?? "");
        }

        /// <summary>
        /// Returns the lowest value, average value, and whether the employee
        /// should be sent to rest now.
        /// </summary>
        private static bool EvaluateNeeds(CharacterEmployee employee, out float minNeed, out float averageNeed)
        {
            minNeed = 100f;
            averageNeed = 100f;
            try
            {
                CharacterNeeds needs = employee.CharacterNeeds;
                if (needs == null || needs.Needs == null) return false;
                float sum = 0f;
                int count = 0;
                for (int i = 0; i < needs.Needs.Count; i++)
                {
                    PhysicalNeed need = needs.Needs[i];
                    if (need == null) continue;
                    float value = need.Value;
                    if (float.IsNaN(value) || float.IsInfinity(value)) continue;
                    if (value < minNeed) minNeed = value;
                    sum += value;
                    count++;
                }
                if (count == 0) return false;
                averageNeed = sum / count;
                return minNeed <= SmartRestStartMin || averageNeed <= SmartRestStartAverage;
            }
            catch
            {
                return false;
            }
        }

        private static float LowestNeedWithoutDecision(CharacterEmployee employee)
        {
            float min = 100f;
            try
            {
                CharacterNeeds needs = employee.CharacterNeeds;
                if (needs == null || needs.Needs == null) return 100f;
                for (int i = 0; i < needs.Needs.Count; i++)
                {
                    PhysicalNeed need = needs.Needs[i];
                    if (need == null) continue;
                    float value = need.Value;
                    if (float.IsNaN(value) || float.IsInfinity(value)) continue;
                    if (value < min) min = value;
                }
            }
            catch
            {
            }
            return min;
        }

        private void ToggleSmartSchedule()
        {
            if (_smartScheduleEnabled)
                DisableSmartSchedule("智能排班已关闭。");
            else
                EnableSmartSchedule();
        }

        private void EnableSmartSchedule()
        {
            try
            {
                if (!_hasPlot)
                {
                    SetStatus("没有可用地块，无法开启智能排班。", true);
                    return;
                }
                int workIndex, restIndex;
                if (!EnsureSmartSchedules(out workIndex, out restIndex))
                {
                    SetStatus("创建智能排班日程失败。", true);
                    return;
                }

                _smartStates.Clear();
                int count = 0;
                ForEachEmployee(employee =>
                {
                    string key = SmartEmployeeKey(employee);
                    if (key.Length == 0) return;
                    int original = employee.ScheduleNumber;
                    if (original == workIndex || original == restIndex) original = 0;
                    _smartStates[key] = new SmartEmployeeState
                    {
                        Resting = false,
                        OriginalSchedule = original,
                        RestGameMinutes = 0f
                    };
                    employee.ScheduleNumber = workIndex;
                    count++;
                });

                _smartScheduleEnabled = true;
                _smartLastTickAt = Time.realtimeSinceStartup;
                _smartRestingCount = 0;
                _smartWorkingCount = count;
                SetStatus("智能排班已开启：正在读取 " + count + " 名员工的饥饿、膀胱、娱乐、卫生、精力需求。");
                MelonLogger.Msg("[Smart] enabled for " + count + " employees. Work schedule #" + workIndex +
                                ", rest schedule #" + restIndex + ".");
            }
            catch (Exception ex)
            {
                _smartScheduleEnabled = false;
                SetStatus("开启智能排班失败: " + ex.Message, true);
                MelonLogger.Error("EnableSmartSchedule failed: " + ex);
            }
        }

        private void DisableSmartSchedule(string reason)
        {
            try
            {
                var schedules = LogisticsScheduleManager.LogisticsSchedules;
                int workIndex = FindScheduleIndex(SmartWorkScheduleName);
                int restIndex = FindScheduleIndex(SmartRestScheduleName);

                ForEachEmployee(employee =>
                {
                    string key = SmartEmployeeKey(employee);
                    SmartEmployeeState state;
                    if (!_smartStates.TryGetValue(key, out state))
                    {
                        // If the mod auto-resumed after loading a save there is
                        // no pre-enable snapshot; fall back to the default schedule.
                        if (employee.ScheduleNumber == workIndex || employee.ScheduleNumber == restIndex)
                        {
                            if (schedules != null && schedules.Count > 0) employee.ScheduleNumber = 0;
                        }
                        return;
                    }

                    int restore = state.OriginalSchedule;
                    if (schedules != null && (restore < 0 || restore >= schedules.Count)) restore = 0;
                    if (restore == workIndex || restore == restIndex) restore = 0;
                    employee.ScheduleNumber = restore;
                    if (employee.IsSleeping) employee.Wake();
                });

                bool wasEnabled = _smartScheduleEnabled;
                _smartStates.Clear();
                _smartScheduleEnabled = false;
                _smartRestingCount = 0;
                _smartWorkingCount = 0;
                if (wasEnabled) SetStatus(reason);
            }
            catch (Exception ex)
            {
                MelonLogger.Error("DisableSmartSchedule failed: " + ex);
                SetStatus("关闭智能排班时恢复日程失败: " + ex.Message, true);
            }
        }

        private void TryAutoResumeSmartSchedule()
        {
            try
            {
                var schedules = LogisticsScheduleManager.LogisticsSchedules;
                if (schedules == null) return;
                int workIndex = FindScheduleIndex(SmartWorkScheduleName);
                int restIndex = FindScheduleIndex(SmartRestScheduleName);
                if (workIndex < 0 || restIndex < 0) return;

                int assigned = 0;
                ForEachEmployee(employee =>
                {
                    if (employee.ScheduleNumber == workIndex || employee.ScheduleNumber == restIndex) assigned++;
                });
                if (assigned == 0) return;

                _smartStates.Clear();
                ForEachEmployee(employee =>
                {
                    string key = SmartEmployeeKey(employee);
                    if (key.Length == 0) return;
                    bool wasResting = employee.ScheduleNumber == restIndex;
                    _smartStates[key] = new SmartEmployeeState
                    {
                        Resting = wasResting,
                        OriginalSchedule = 0,
                        RestGameMinutes = 0f
                    };
                });
                _smartScheduleEnabled = true;
                _smartLastTickAt = Time.realtimeSinceStartup;
                MelonLogger.Msg("[Smart] auto-resumed after load for " + assigned +
                                " employees on toolbox schedules.");
                SetStatus("检测到上次保存的智能排班，已自动接续。");
            }
            catch (Exception ex)
            {
                MelonLogger.Error("TryAutoResumeSmartSchedule failed: " + ex);
            }
        }

        private void SendToRest(CharacterEmployee employee, SmartEmployeeState state, float minNeed, float averageNeed)
        {
            state.Resting = true;
            state.RestGameMinutes = 0f;
            if (employee.ScheduleNumber != _smartRestScheduleIndex)
                employee.ScheduleNumber = _smartRestScheduleIndex;
            MelonLogger.Msg("[Smart] rest: " + SmartEmployeeName(employee) + " (lowest=" +
                            minNeed.ToString("0.0") + ", average=" + averageNeed.ToString("0.0") + ")");
        }

        private void ReturnToWork(CharacterEmployee employee, SmartEmployeeState state, string reason)
        {
            state.Resting = false;
            state.RestGameMinutes = 0f;
            if (employee.ScheduleNumber != _smartWorkScheduleIndex)
                employee.ScheduleNumber = _smartWorkScheduleIndex;
            bool wasSleeping = employee.IsSleeping;
            // CharacterEmployee.Wake() restores all needs and resets its
            // behaviour tree. On plot #1 the game does not send Home-schedule
            // employees away; they take off-work time on site instead. Ending
            // rest here by Wake works for both plot types.
            employee.Wake();
            float lowest = LowestNeedWithoutDecision(employee);
            MelonLogger.Msg("[Smart] work: " + SmartEmployeeName(employee) + " (" + reason +
                            ", woke=" + wasSleeping + ", lowest=" + lowest.ToString("0.0") + ")");
        }

        private static List<CharacterEmployee> GetLivePlotEmployees(Plot plot)
        {
            List<CharacterEmployee> result = new List<CharacterEmployee>();
            try
            {
                if (plot == null || plot.PlotFacilityLogistics == null) return result;
                CharacterLogistics logistics = plot.PlotFacilityLogistics.CharacterLogistics;
                if (logistics == null || logistics.EmployeesByType == null) return result;
                for (int t = 0; t < StaffTypes.Length; t++)
                {
                    Il2CppSystem.Collections.Generic.List<CharacterEmployee> list;
                    if (!logistics.EmployeesByType.TryGetValue(StaffTypes[t], out list) || list == null) continue;
                    for (int i = 0; i < list.Count; i++)
                    {
                        CharacterEmployee employee = list[i];
                        if (employee == null || employee.IsDead || employee.isFired) continue;
                        result.Add(employee);
                    }
                }
            }
            catch
            {
            }
            return result;
        }

        private void UpdateSmartScheduling(float now)
        {
            if (!_smartResumeChecked && _hasPlot && !_smartScheduleEnabled)
            {
                _smartResumeChecked = true;
                TryAutoResumeSmartSchedule();
            }
            if (!_smartScheduleEnabled) return;

            float realDelta = _smartLastTickAt > 0f ? Mathf.Max(0f, now - _smartLastTickAt) : 0f;
            _smartLastTickAt = now;
            float speed = 1f;
            try { speed = TimeManager.TimeMultiplier; } catch { }
            if (speed < 0f) speed = 0f;
            float gameMinutes = realDelta * speed;

            try
            {
                int workIndex, restIndex;
                if (!EnsureSmartSchedules(out workIndex, out restIndex))
                {
                    DisableSmartSchedule("智能排班日程丢失，已关闭。");
                    return;
                }

                var plots = Plots_Coordinator.PurchasedPlots;
                if (plots == null) return;

                int restingTotal = 0;
                int workingTotal = 0;
                float lowestOverAll = 100f;
                float sumOverAll = 0f;
                int measuredCount = 0;

                for (int p = 0; p < plots.Count; p++)
                {
                    Plot plot = plots[p];
                    if (plot == null || !plot.Purchased || plot.PlotFacilityLogistics == null) continue;
                    List<CharacterEmployee> staff = GetLivePlotEmployees(plot);
                    if (staff.Count == 0) continue;

                    // Register new hires and repair missing entries. New hires
                    // start on the work schedule and are immediately evaluated.
                    for (int i = 0; i < staff.Count; i++)
                    {
                        CharacterEmployee employee = staff[i];
                        string key = SmartEmployeeKey(employee);
                        if (key.Length == 0) continue;
                        if (_smartStates.ContainsKey(key)) continue;

                        int original = employee.ScheduleNumber;
                        if (original == workIndex || original == restIndex) original = 0;
                        SmartEmployeeState fresh = new SmartEmployeeState
                        {
                            Resting = false,
                            OriginalSchedule = original,
                            RestGameMinutes = 0f
                        };
                        _smartStates[key] = fresh;
                        employee.ScheduleNumber = workIndex;
                    }

                    // First let resting employees finish their recovery turn.
                    int restingHere = 0;
                    for (int i = 0; i < staff.Count; i++)
                    {
                        CharacterEmployee employee = staff[i];
                        SmartEmployeeState state;
                        if (!_smartStates.TryGetValue(SmartEmployeeKey(employee), out state) || !state.Resting) continue;
                        restingHere++;
                        state.RestGameMinutes += gameMinutes;

                        if (state.RestGameMinutes >= SmartRestMinutes)
                        {
                            ReturnToWork(employee, state, "休息满 " + SmartRestMinutes.ToString("0") + " 游戏分钟");
                            restingHere--;
                            continue;
                        }

                        if (!employee.IsSleeping)
                        {
                            float currentMin = LowestNeedWithoutDecision(employee);
                            // Early return if the employee recovered all the way
                            // on their own while off work (meals, a bed, etc.).
                            if (currentMin >= SmartRecoveredMin)
                            {
                                ReturnToWork(employee, state, "需求已恢复");
                                restingHere--;
                                continue;
                            }
                            if (employee.ScheduleNumber != restIndex)
                                employee.ScheduleNumber = restIndex;
                        }
                    }

                    // Collect working employees whose needs are too low.
                    List<SmartCandidate> candidates = new List<SmartCandidate>();
                    for (int i = 0; i < staff.Count; i++)
                    {
                        CharacterEmployee employee = staff[i];
                        SmartEmployeeState state;
                        if (!_smartStates.TryGetValue(SmartEmployeeKey(employee), out state)) continue;

                        float minNeed, averageNeed;
                        EvaluateNeeds(employee, out minNeed, out averageNeed);
                        if (minNeed < lowestOverAll) lowestOverAll = minNeed;
                        sumOverAll += averageNeed;
                        measuredCount++;

                        if (state.Resting)
                        {
                            restingTotal++;
                        }
                        else
                        {
                            workingTotal++;
                            if (employee.ScheduleNumber != workIndex)
                                employee.ScheduleNumber = workIndex;

                            if (minNeed <= SmartRestStartMin || averageNeed <= SmartRestStartAverage)
                            {
                                candidates.Add(new SmartCandidate
                                {
                                    Employee = employee,
                                    State = state,
                                    MinNeed = minNeed,
                                    AverageNeed = averageNeed
                                });
                            }
                        }
                    }

                    // Rotate rest turns. At most one third of a plot's staff
                    // (minimum one) rests at once; an emergency-level need can
                    // override the cap so nobody is left at zero.
                    candidates.Sort((left, right) =>
                    {
                        int result = left.MinNeed.CompareTo(right.MinNeed);
                        if (result != 0) return result;
                        return left.AverageNeed.CompareTo(right.AverageNeed);
                    });
                    int restLimit = Math.Max(1, staff.Count / 3);
                    int canRest = Math.Max(0, restLimit - restingHere);
                    for (int i = 0; i < candidates.Count; i++)
                    {
                        SmartCandidate candidate = candidates[i];
                        bool emergency = candidate.MinNeed <= SmartEmergencyNeed;
                        if (canRest <= 0 && !emergency) continue;
                        bool wasWorking = !candidate.State.Resting;
                        SendToRest(candidate.Employee, candidate.State, candidate.MinNeed, candidate.AverageNeed);
                        restingHere++;
                        restingTotal++;
                        if (wasWorking) workingTotal--;
                        if (canRest > 0) canRest--;
                    }
                }

                _smartRestingCount = restingTotal;
                _smartWorkingCount = workingTotal;
                _smartLowestNeed = measuredCount > 0 ? lowestOverAll : 100f;
                _smartAverageNeed = measuredCount > 0 ? sumOverAll / measuredCount : 100f;
            }
            catch (Exception ex)
            {
                MelonLogger.Error("UpdateSmartScheduling failed: " + ex);
            }
        }

#if TOOLBOX_TEST
        private void LogNeedsForTesting()
        {
            MelonLogger.Msg("TEST NEEDS begin");
            ForEachEmployee(employee =>
            {
                string line = "TEST NEED " + SmartEmployeeName(employee) + " schedule=" + employee.ScheduleNumber +
                              " sleep=" + employee.IsSleeping + " working=" + employee.CharacterSystems.IsWorking;
                CharacterNeeds needs = employee.CharacterNeeds;
                if (needs != null && needs.Needs != null)
                {
                    for (int i = 0; i < needs.Needs.Count; i++)
                    {
                        PhysicalNeed need = needs.Needs[i];
                        if (need == null) continue;
                        line += " | " + need.needType + "=" + need.Value.ToString("0.0") +
                                " b=" + need.baseReductionRate.ToString("0.###") +
                                " w=" + need.workReductionRate.ToString("0.###") +
                                " low=" + need.lowerServeThreshold.ToString("0.0") +
                                " high=" + need.upperServeThreshold.ToString("0.0") +
                                " sat=" + need.satisfactionLevel.ToString("0.0") +
                                " affected=" + need.isAffectedByWork;
                    }
                }
                MelonLogger.Msg(line);
            });
            MelonLogger.Msg("TEST NEEDS end");
        }

        private void LowerOneEmployeesNeedsForTesting()
        {
            int lowered = 0;
            ForEachEmployee(employee =>
            {
                CharacterNeeds needs = employee.CharacterNeeds;
                if (needs == null || needs.Needs == null) return;
                for (int i = 0; i < needs.Needs.Count; i++)
                {
                    PhysicalNeed need = needs.Needs[i];
                    if (need != null) need.Value = 25f;
                }
                lowered++;
                MelonLogger.Msg("TEST lowered all needs to 25 for " + SmartEmployeeName(employee));
            });
            MelonLogger.Msg("TEST total employees lowered: " + lowered);
        }
#endif
    }
}
