using System;
using System.IO;
using Athanasia.Core.Engine;
using Athanasia.Core.Map;
using Athanasia.Core.Models;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;

namespace Athanasia.Editor.Playtest
{
    using Board = Athanasia.Core.Models.Board;
    public static class HeadlessPlaytestRunner
    {
        private const string OutputRelativePath = "Reports/headless_playtest_summary.json";

        public static void RunBatch()
        {
            MapDefinition map = CanonicalMapFactory.CreateCanonicalJourneyMap();
            Board board = BoardAdapter.BuildBoard(map);

            SoakSimulationReport report = HeadlessMatchSimulator.RunSoak(
                board,
                matchCount: 100,
                baseSeed: 1000,
                maxStepsPerMatch: 4000,
                minPlayers: 4,
                maxPlayers: 7);

            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string reportPath = Path.Combine(projectRoot, OutputRelativePath);
            string reportDir = Path.GetDirectoryName(reportPath);
            if (!string.IsNullOrEmpty(reportDir))
            {
                Directory.CreateDirectory(reportDir);
            }

            string json = JsonConvert.SerializeObject(report, Formatting.Indented);
            File.WriteAllText(reportPath, json);

            Debug.Log(
                $"[HeadlessPlaytestRunner] Completed {report.CompletedMatches}/{report.MatchesRun} matches. " +
                $"Stuck={report.StuckCount}, Violations={report.InvariantViolations.Count}, " +
                $"AninagWins={report.AninagWins}, AninoWins={report.AninoWins}. Report: {reportPath}");

            if (!report.AllPassed)
            {
                string violations = string.Join(" | ", report.InvariantViolations);
                Debug.LogError($"[HeadlessPlaytestRunner] Soak failed: {violations}");
                if (Application.isBatchMode)
                {
                    EditorApplication.Exit(1);
                }
                return;
            }

            if (Application.isBatchMode)
            {
                EditorApplication.Exit(0);
            }
        }
    }
}
