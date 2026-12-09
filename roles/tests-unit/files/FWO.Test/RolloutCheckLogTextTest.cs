using FWO.Data;
using FWO.Data.Workflow;
using FWO.Services.Workflow;
using NUnit.Framework;

namespace FWO.Test
{
    [TestFixture]
    internal class RolloutCheckLogTextTest
    {
        private const long kTicketId = 42;
        private const int kCheckedState = 249;
        private static readonly DateTime kImplementationDone = new(2026, 11, 11, 9, 30, 0);
        private static readonly DateTime kStateEntry = new(2026, 11, 11, 10, 0, 0);
        private static readonly List<Management> kManagements =
        [
            new() { Id = 1, Name = "MDS" },
            new() { Id = 2, Name = "Domain A", SuperManagerId = 1 },
            new() { Id = 3, Name = "fw-east" },
            new() { Id = 4, Name = "fw-west" }
        ];

        private static WfTicket CreateTicket(params WfReqTask[] reqTasks)
        {
            WfTicket ticket = new() { Id = kTicketId, StateId = kCheckedState };
            ticket.Tasks.AddRange(reqTasks);
            return ticket;
        }

        private static WfReqTask CreateReqTask(long id, int? managementId, DateTime? stop, params WfImplTask[] implTasks)
        {
            WfReqTask reqTask = new() { Id = id, ManagementId = managementId, Stop = stop };
            reqTask.ImplementationTasks.AddRange(implTasks);
            return reqTask;
        }

        private static WfImplTask CreateImplTask(long id, int? managementId, DateTime? stop)
        {
            return new WfImplTask { Id = id, ManagementId = managementId, Stop = stop };
        }

        private static ImportControl CreateImport(int managementId, DateTime startTime)
        {
            return new ImportControl { MgmId = managementId, StartTime = startTime, StopTime = startTime.AddMinutes(1), SuccessfulImport = true };
        }

        private static string Build(WfTicket ticket, List<ImportControl> imports, DateTime? stateEntry, string label = "")
        {
            RolloutCheckImportData importData = new(kManagements, imports);
            RolloutCheckResult result = RolloutCheckEvaluator.Evaluate(ticket, importData, stateEntry);
            return RolloutCheckLogText.Build(ticket, importData, result, label);
        }

        [Test]
        public void Build_Passed_ShowsReviewStartTasksSuperManagementImportAndLabel()
        {
            WfTicket ticket = CreateTicket(CreateReqTask(5, 9, null, CreateImplTask(6, 2, kImplementationDone)));

            string text = Build(ticket, [CreateImport(1, kImplementationDone.AddMinutes(5))], kStateEntry, " rollout_ok ");

            Assert.That(text, Is.EqualTo("Ticket 42 in state 249: passed; "
                + "review start 2026-11-11 09:30:00 (latest stop date of the tasks); "
                + "tasks: implementation task 6 of request task 5 (management 2, stop 2026-11-11 09:30:00); "
                + "managements: Domain A (2) imported with super management MDS (1): imported, latest successful import started 2026-11-11 09:35:00; "
                + "result stored under label 'rollout_ok'."));
        }

        [Test]
        public void Build_NotPassed_ShowsEveryManagementWithItsVerdictAndLatestImport()
        {
            WfTicket ticket = CreateTicket(CreateReqTask(5, null, null,
                CreateImplTask(6, 1, kImplementationDone),
                CreateImplTask(7, 3, kImplementationDone),
                CreateImplTask(8, 4, kImplementationDone)));
            List<ImportControl> imports = [CreateImport(1, kImplementationDone.AddMinutes(1)), CreateImport(3, kImplementationDone.AddMinutes(-10))];

            string text = Build(ticket, imports, kStateEntry);

            Assert.Multiple(() =>
            {
                Assert.That(text, Does.StartWith("Ticket 42 in state 249: not passed; "));
                Assert.That(text, Does.Contain("managements: MDS (1): imported, latest successful import started 2026-11-11 09:31:00, "
                    + "fw-east (3): missing, latest successful import started 2026-11-11 09:20:00, "
                    + "fw-west (4): missing, no successful import."));
                Assert.That(text, Does.Not.Contain("label"));
            });
        }

        [Test]
        public void Build_TaskWithoutStopDate_NamesStateEntryAsReviewStart()
        {
            WfTicket ticket = CreateTicket(CreateReqTask(5, 3, null, CreateImplTask(6, 3, kImplementationDone), CreateImplTask(7, 3, null)));

            string text = Build(ticket, [], kStateEntry);

            Assert.Multiple(() =>
            {
                Assert.That(text, Does.Contain("review start 2026-11-11 10:00:00 (state entry, as 1 of 2 task(s) have no stop date)"));
                Assert.That(text, Does.Contain("implementation task 7 of request task 5 (management 3, stop none)"));
            });
        }

        [Test]
        public void Build_RequestTaskWithoutImplementationTasks_IsListedAsTask()
        {
            WfTicket ticket = CreateTicket(CreateReqTask(5, null, kImplementationDone));

            string text = Build(ticket, [], kStateEntry);

            Assert.Multiple(() =>
            {
                Assert.That(text, Does.Contain("tasks: request task 5 (management none, stop 2026-11-11 09:30:00)"));
                Assert.That(text, Does.Contain("managements: none involved"));
                Assert.That(text, Does.Contain(": passed;"));
            });
        }

        [Test]
        public void Build_TicketWithoutTasks_NamesStateEntryAndNoTasks()
        {
            string text = Build(CreateTicket(), [], kStateEntry);

            Assert.Multiple(() =>
            {
                Assert.That(text, Does.Contain("review start 2026-11-11 10:00:00 (state entry, as the ticket has no tasks)"));
                Assert.That(text, Does.Contain("tasks: none"));
            });
        }

        [Test]
        public void Build_UnknownReviewStart_ExplainsWhyEveryManagementIsMissing()
        {
            WfTicket ticket = CreateTicket(CreateReqTask(5, 3, null));

            string text = Build(ticket, [CreateImport(3, kImplementationDone)], null);

            Assert.Multiple(() =>
            {
                Assert.That(text, Does.Contain("review start unknown (a task has no stop date and no state change into the current state is recorded), "
                    + "so every involved management counts as missing"));
                Assert.That(text, Does.Contain("fw-east (3): missing, latest successful import started 2026-11-11 09:30:00"));
            });
        }
    }
}
