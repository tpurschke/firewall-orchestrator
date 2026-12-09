using System.Globalization;
using FWO.Data.Workflow;

namespace FWO.Services.Workflow
{
    /// <summary>
    /// Builds the debug log text of a rollout check with everything the result depends on: the review start and
    /// where it comes from, the stop date of every task, and for every involved management the management whose
    /// import covers it, the start of its latest successful import and whether it counts as imported.
    /// </summary>
    public static class RolloutCheckLogText
    {
        private const string kDateFormat = "yyyy-MM-dd HH:mm:ss";
        private const string kPartSeparator = "; ";
        private const string kItemSeparator = ", ";

        /// <summary>
        /// Builds the log text of a rollout check.
        /// </summary>
        /// <param name="ticket">Checked ticket with its request and implementation tasks.</param>
        /// <param name="importData">Management hierarchy and latest imports the check used.</param>
        /// <param name="result">Result of the check.</param>
        /// <param name="checkResultLabel">Label the result is stored under in the request tasks, empty for none.</param>
        /// <returns>The log text.</returns>
        public static string Build(WfTicket ticket, RolloutCheckImportData importData, RolloutCheckResult result, string checkResultLabel)
        {
            List<RolloutCheckTaskCompletion> completions = RolloutCheckEvaluator.GetTaskCompletions(ticket);
            List<string> parts =
            [
                $"Ticket {ticket.Id} in state {ticket.StateId}: {(result.Passed ? "passed" : "not passed")}",
                $"review start {DescribeReviewStart(completions, result.ReviewStart)}",
                $"tasks: {DescribeTaskCompletions(completions)}",
                $"managements: {DescribeManagements(importData, result)}"
            ];
            if (!string.IsNullOrWhiteSpace(checkResultLabel))
            {
                parts.Add($"result stored under label '{checkResultLabel.Trim()}'");
            }
            return string.Join(kPartSeparator, parts) + ".";
        }

        private static string DescribeReviewStart(List<RolloutCheckTaskCompletion> completions, DateTime? reviewStart)
        {
            if (reviewStart is not DateTime start)
            {
                return "unknown (a task has no stop date and no state change into the current state is recorded), "
                    + "so every involved management counts as missing";
            }
            if (RolloutCheckEvaluator.IsCompletionKnownFromTasks(completions))
            {
                return $"{Format(start)} (latest stop date of the tasks)";
            }

            string reason = completions.Count == 0
                ? "the ticket has no tasks"
                : $"{completions.Count(completion => completion.Stop == null)} of {completions.Count} task(s) have no stop date";
            return $"{Format(start)} (state entry, as {reason})";
        }

        private static string DescribeTaskCompletions(List<RolloutCheckTaskCompletion> completions)
        {
            if (completions.Count == 0)
            {
                return "none";
            }
            return string.Join(kItemSeparator, completions.Select(DescribeTaskCompletion));
        }

        private static string DescribeTaskCompletion(RolloutCheckTaskCompletion completion)
        {
            string task = completion.ImplementationTaskId is long implementationTaskId
                ? $"implementation task {implementationTaskId} of request task {completion.RequestTaskId}"
                : $"request task {completion.RequestTaskId}";
            string management = completion.ManagementId?.ToString(CultureInfo.InvariantCulture) ?? "none";
            string stop = completion.Stop is DateTime stopDate ? Format(stopDate) : "none";
            return $"{task} (management {management}, stop {stop})";
        }

        private static string DescribeManagements(RolloutCheckImportData importData, RolloutCheckResult result)
        {
            if (result.InvolvedManagementIds.Count == 0)
            {
                return "none involved";
            }
            return string.Join(kItemSeparator, result.InvolvedManagementIds.Select(managementId =>
                DescribeManagement(importData, managementId, result.MissingManagementIds.Contains(managementId))));
        }

        private static string DescribeManagement(RolloutCheckImportData importData, int managementId, bool missing)
        {
            string management = $"{importData.GetManagementName(managementId)} ({managementId})";
            int importManagementId = importData.GetImportManagementId(managementId);
            if (importManagementId != managementId)
            {
                management += $" imported with super management {importData.GetManagementName(importManagementId)} ({importManagementId})";
            }

            string latestImport = importData.GetLatestImportStart(managementId) is DateTime importStart
                ? $"latest successful import started {Format(importStart)}"
                : "no successful import";
            return $"{management}: {(missing ? "missing" : "imported")}, {latestImport}";
        }

        private static string Format(DateTime time)
        {
            return time.ToString(kDateFormat, CultureInfo.InvariantCulture);
        }
    }
}
