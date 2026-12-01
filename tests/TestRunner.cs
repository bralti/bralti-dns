using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows.Interop;
using System.Windows.Media;

namespace BraltiDNS.Tests
{
    public static class TestRunner
    {
        [STAThread]
        public static int Main(string[] args)
        {
            RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;

            int passed = 0;
            int failed = 0;
            List<string> failures = new List<string>();
            Stopwatch sw = Stopwatch.StartNew();

            Action<string, bool, string> record = delegate(string name, bool ok, string detail)
            {
                if (ok)
                {
                    passed++;
                    Console.WriteLine("[PASS] " + name + " -> " + (detail ?? "OK"));
                }
                else
                {
                    failed++;
                    string line = "[FAIL] " + name + " -> " + (detail ?? "FAILED");
                    Console.WriteLine(line);
                    failures.Add(line);
                }
            };

            Console.WriteLine("=== BraltiDNS v2.0 Automated Test Suite ===");

            RunSuite("CoreAndMigrationTests", delegate() { CoreAndMigrationTests.RunAll(record); }, record);
            RunSuite("ServiceOrchestratorTests", delegate() { ServiceOrchestratorTests.RunAll(record); }, record);
            RunSuite("IpcSecurityTests", delegate() { IpcSecurityTests.RunAll(record); }, record);
            RunSuite("UiContractTests", delegate() { UiContractTests.RunAll(record); }, record);

            sw.Stop();
            Console.WriteLine("-------------------------------------------");
            Console.WriteLine(
                "Summary: " + passed + " passed, " + failed + " failed (" + sw.ElapsedMilliseconds + " ms)");

            if (failed > 0)
            {
                Console.WriteLine("Failures:");
                for (int i = 0; i < failures.Count; i++)
                {
                    Console.WriteLine("  " + failures[i]);
                }
            }

            return failed == 0 ? 0 : 1;
        }

        private static void RunSuite(string suiteName, Action runAction, Action<string, bool, string> record)
        {
            Console.WriteLine();
            Console.WriteLine("--- " + suiteName + " ---");
            try
            {
                runAction();
            }
            catch (Exception ex)
            {
                record(suiteName + ".SuiteException", false, ex.ToString());
            }
        }
    }
}
