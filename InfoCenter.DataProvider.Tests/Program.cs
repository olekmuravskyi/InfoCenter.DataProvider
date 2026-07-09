using NUnit.Engine;
using NUnit.Framework.Interfaces;
using System;
using System.Xml;

namespace InfoCenter.DataProvider.Tests.UnitTestRunner
{
    public class CustomTestListener : ITestEventListener
    {
        private bool _hasFailures = false;

        public bool HasFailures => _hasFailures;


        // This method will capture all the events as XML strings.
        public void OnTestEvent(string report)
        {
            // Parse the XML to determine if the event indicates a failure
            try
            {
                var xmlReport = new XmlDocument();
                xmlReport.LoadXml(report);

                var testResultNode = xmlReport.SelectSingleNode("//test-case");

                if (testResultNode != null && testResultNode.Attributes["result"]?.Value == "Failed")
                {
                    Console.WriteLine($"Test Failed: {testResultNode.Attributes["fullname"]?.Value}");
                    _hasFailures = true;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("Parsing test result XML by test runner failed.");
            }
        }
    }

    internal class Program
    {
        static int Main(string[] args)
        {
            // Create a new test engine instance
            ITestEngine testEngine = TestEngineActivator.CreateInstance();

            string dllPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
                @"InfoCenter.DataProvider.Tests.dll");

            // Create a test package, pointing to the assembly containing the tests
            TestPackage testPackage = new TestPackage(dllPath);

            // Set the result path using a string specifying the location of the output file
            string resultFile = args.Length > 0 ? args[0] : "InfoCenter.DataProvider.Tests.xml";
            string resultFilePath = Path.GetFullPath(
                    Path.Combine(Environment.CurrentDirectory, resultFile));

            // Create the custom listener
            CustomTestListener testListener = new CustomTestListener();

            // Run the tests
            using (ITestRunner runner = testEngine.GetRunner(testPackage))
            {
                var testResult = runner.Run(testListener, NUnit.Engine.TestFilter.Empty);

                // Save the XML result to a file
                using (var writer = XmlWriter.Create(resultFilePath, new XmlWriterSettings { Indent = true }))
                {
                    testResult.WriteTo(writer);
                }

                // Process the results (e.g., output to console, log, etc.)
                //Console.WriteLine(testResult.OuterXml);
            }

            // Dispose of the test engine
            testEngine.Dispose();

            int ret = testListener.HasFailures ? 1 : 0; // 1 = failure
            return ret;
        }
    }
}
