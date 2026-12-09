using FWO.Data;
using FWO.Data.Workflow;

namespace FWO.Services.Workflow
{
    /// <summary>
    /// Result of the rollout check of a ticket.
    /// </summary>
    /// <param name="Passed">True when every involved management has been imported after the implementation.</param>
    /// <param name="ReviewStart">Time after which the imports have to have started (completion of the implementation),
    /// null when it cannot be determined.</param>
    /// <param name="InvolvedManagementIds">Managements the ticket was implemented on.</param>
    /// <param name="MissingManagementIds">Involved managements without a successful import since the review start.</param>
    public sealed record RolloutCheckResult(bool Passed, DateTime? ReviewStart, List<int> InvolvedManagementIds, List<int> MissingManagementIds);

    /// <summary>
    /// Completion of one task of a ticket as seen by the rollout check: an implementation task, or the request task
    /// itself when it has no implementation tasks.
    /// </summary>
    /// <param name="RequestTaskId">Id of the request task.</param>
    /// <param name="ImplementationTaskId">Id of the implementation task, null for a request task without implementation tasks.</param>
    /// <param name="ManagementId">Management the task was implemented on (that of the request task when the
    /// implementation task has none), null when unknown.</param>
    /// <param name="Stop">Stop date of the task, null when it has none.</param>
    public sealed record RolloutCheckTaskCompletion(long RequestTaskId, long? ImplementationTaskId, int? ManagementId, DateTime? Stop);

    /// <summary>
    /// Management hierarchy and latest successful imports used by the rollout check.
    /// Since 9.0 sub-managements are imported together with their super management, so the import of a
    /// sub-management is the one of its super management.
    /// </summary>
    public sealed class RolloutCheckImportData
    {
        private readonly Dictionary<int, Management> managementsById;
        private readonly Dictionary<int, DateTime> latestImportStartByManagementId;

        /// <summary>
        /// Creates the import data.
        /// </summary>
        /// <param name="managements">All managements, with their super management ids.</param>
        /// <param name="latestImports">Latest successful import per (super) management.</param>
        public RolloutCheckImportData(List<Management> managements, List<ImportControl> latestImports)
        {
            managementsById = managements
                .GroupBy(management => management.Id)
                .ToDictionary(group => group.Key, group => group.First());
            latestImportStartByManagementId = latestImports
                .Where(import => import.MgmId.HasValue && import.StartTime.HasValue)
                .GroupBy(import => import.MgmId!.Value)
                .ToDictionary(group => group.Key, group => group.Max(import => import.StartTime!.Value));
        }

        /// <summary>
        /// Returns the id of the management whose import covers the given management.
        /// </summary>
        /// <param name="managementId">Id of the management.</param>
        /// <returns>The id of the super management, or the id itself for a stand-alone management.</returns>
        public int GetImportManagementId(int managementId)
        {
            return managementsById.TryGetValue(managementId, out Management? management) && management.SuperManagerId.HasValue
                ? management.SuperManagerId.Value
                : managementId;
        }

        /// <summary>
        /// Checks whether the management has been imported successfully by an import started after the given time.
        /// </summary>
        /// <param name="managementId">Id of the management.</param>
        /// <param name="since">Time after which the import must have started.</param>
        /// <returns>True when such an import exists.</returns>
        public bool IsImportedAfter(int managementId, DateTime since)
        {
            return GetLatestImportStart(managementId) is DateTime importStart && importStart > since;
        }

        /// <summary>
        /// Returns the start of the latest successful import covering the management (that of its super management
        /// for a sub-management).
        /// </summary>
        /// <param name="managementId">Id of the management.</param>
        /// <returns>The start time, or null when no successful import is known.</returns>
        public DateTime? GetLatestImportStart(int managementId)
        {
            return latestImportStartByManagementId.TryGetValue(GetImportManagementId(managementId), out DateTime importStart)
                ? importStart
                : null;
        }

        /// <summary>
        /// Returns the name of the management, or its id when it is unknown.
        /// </summary>
        /// <param name="managementId">Id of the management.</param>
        /// <returns>Name of the management.</returns>
        public string GetManagementName(int managementId)
        {
            return managementsById.TryGetValue(managementId, out Management? management) && !string.IsNullOrWhiteSpace(management.Name)
                ? management.Name
                : managementId.ToString();
        }
    }

    /// <summary>
    /// Decides whether the rollout of a ticket has been confirmed by the imports of all involved managements.
    /// </summary>
    public static class RolloutCheckEvaluator
    {
        /// <summary>
        /// Evaluates the rollout check of a ticket.
        /// </summary>
        /// <param name="ticket">Ticket with its request and implementation tasks.</param>
        /// <param name="importData">Management hierarchy and latest imports.</param>
        /// <param name="stateEntry">Time the ticket entered its current state, used when the completion of the
        /// implementation is not known from the tasks.</param>
        /// <returns>The result of the check.</returns>
        public static RolloutCheckResult Evaluate(WfTicket ticket, RolloutCheckImportData importData, DateTime? stateEntry)
        {
            List<int> involvedManagementIds = GetInvolvedManagementIds(ticket);
            DateTime? reviewStart = GetReviewStart(ticket, stateEntry);
            List<int> missingManagementIds = reviewStart is DateTime since
                ? [.. involvedManagementIds.Where(managementId => !importData.IsImportedAfter(managementId, since))]
                : [.. involvedManagementIds];
            return new RolloutCheckResult(missingManagementIds.Count == 0, reviewStart, involvedManagementIds, missingManagementIds);
        }

        /// <summary>
        /// Returns the managements the ticket was implemented on: those of the implementation tasks, or that of
        /// the request task when it has no implementation tasks.
        /// </summary>
        /// <param name="ticket">Ticket with its request and implementation tasks.</param>
        /// <returns>Distinct, ascending management ids.</returns>
        public static List<int> GetInvolvedManagementIds(WfTicket ticket)
        {
            SortedSet<int> managementIds = [];
            foreach (RolloutCheckTaskCompletion completion in GetTaskCompletions(ticket))
            {
                AddManagementId(managementIds, completion.ManagementId);
            }
            return [.. managementIds];
        }

        /// <summary>
        /// Returns the tasks whose completion the rollout check waits for: the implementation tasks, or the request
        /// task when it has no implementation tasks.
        /// </summary>
        /// <param name="ticket">Ticket with its request and implementation tasks.</param>
        /// <returns>The completions in the order of the tasks.</returns>
        public static List<RolloutCheckTaskCompletion> GetTaskCompletions(WfTicket ticket)
        {
            List<RolloutCheckTaskCompletion> completions = [];
            foreach (WfReqTask reqTask in ticket.Tasks)
            {
                if (reqTask.ImplementationTasks.Count == 0)
                {
                    completions.Add(new RolloutCheckTaskCompletion(reqTask.Id, null, reqTask.ManagementId, reqTask.Stop));
                    continue;
                }
                completions.AddRange(reqTask.ImplementationTasks.Select(implTask =>
                    new RolloutCheckTaskCompletion(reqTask.Id, implTask.Id, implTask.ManagementId ?? reqTask.ManagementId, implTask.Stop)));
            }
            return completions;
        }

        /// <summary>
        /// Checks whether the completion of the implementation is known from the tasks, i.e. the ticket has tasks
        /// and every one of them has a stop date. Otherwise the time the ticket entered its state is used.
        /// </summary>
        /// <param name="completions">Completions of the tasks of the ticket.</param>
        /// <returns>True when every task has a stop date.</returns>
        public static bool IsCompletionKnownFromTasks(List<RolloutCheckTaskCompletion> completions)
        {
            return completions.Count > 0 && completions.All(completion => completion.Stop != null);
        }

        /// <summary>
        /// Returns the time the implementation of the ticket was completed: the latest stop date of its
        /// implementation tasks, or of the request task when it has no implementation tasks. When a task has
        /// no stop date, the time the ticket entered its state is used, since the ticket only reached the
        /// checked state after all tasks were done.
        /// </summary>
        /// <param name="ticket">Ticket with its request and implementation tasks.</param>
        /// <param name="stateEntry">Time the ticket entered its current state, if known.</param>
        /// <returns>The review start date, or null when it cannot be determined.</returns>
        public static DateTime? GetReviewStart(WfTicket ticket, DateTime? stateEntry)
        {
            List<RolloutCheckTaskCompletion> completions = GetTaskCompletions(ticket);
            if (!IsCompletionKnownFromTasks(completions))
            {
                return stateEntry;
            }
            return completions.Max(completion => completion.Stop);
        }

        private static void AddManagementId(SortedSet<int> managementIds, int? managementId)
        {
            if (managementId is int id && id > 0)
            {
                managementIds.Add(id);
            }
        }
    }
}
