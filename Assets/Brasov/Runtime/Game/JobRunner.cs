using System.Collections.Generic;
using Brasov.Content;
using Brasov.Jobs;
using Brasov.Sim;
using Brasov.World;
using UnityEngine;

namespace Brasov.Game
{
    /// <summary>
    /// Runs a work shift: generates tasks, places the markers, checks arrival, stops and waiting, opens the
    /// minigames, measures distance and time, and hands finished tasks to the session (which pays locally or
    /// asks the server online).
    /// </summary>
    public sealed class JobRunner
    {
        readonly GameSession _s;
        public JobDef Job { get; private set; }
        public JobTask Task { get; private set; }
        public int StepIndex { get; private set; }
        public int OfferId { get; private set; } = -1;
        public VehicleController JobCar { get; private set; }
        public float TaskSeconds { get; private set; }
        public float WaitLeft { get; private set; }
        public bool Active => Job != null;
        public bool WaitingForResult { get; private set; }
        public TaskStep Step => Task != null && StepIndex < Task.steps.Count ? Task.steps[StepIndex] : null;

        Marker _marker, _carMarker;
        float _km, _qualitySum, _retry;
        int _qualityCount, _index;
        Vector3 _lastPos;
        bool _inMinigame;

        public JobRunner(GameSession s) { _s = s; }

        public void Begin()
        {
            // A shift saved in the middle (local): resume it.
            var shift = _s.JobState.shift;
            if (shift != null)
            {
                var job = JobCatalog.Get(shift.jobId);
                if (job == null) _s.JobState.shift = null;
                else Resume(job, shift.tasksDone);
            }
        }

        public void End()
        {
            ClearMarkers();
            Job = null;
            Task = null;
        }

        /// <summary>Starts a shift of a job the player works at. Returns true when it started.</summary>
        public bool StartShift(JobDef job)
        {
            if (Active) { _s.Toast(new LocText("Finish your current shift first.", "Termină întâi tura curentă."), Ui.Bad); return false; }
            if (!_s.JobState.StartShift(job, _s.Time, out var reason))
            {
                _s.Toast(reason, Ui.Bad);
                return false;
            }
            _s.Toast(reason, Ui.Good);
            GameRoot.I.Ui.Banner(job.title.Value, job.employer.Value, 3f);
            Resume(job, 0);
            return true;
        }

        /// <summary>A single task from the online job board (gig work, no shift).</summary>
        public bool StartOffer(JobDef job, int offerId, JobTask task)
        {
            if (Active) { _s.Toast(new LocText("Finish your current task first.", "Termină întâi sarcina curentă."), Ui.Bad); return false; }
            Job = job;
            _index = task.index;
            EnsureVehicle();
            SetTask(task, offerId);
            return true;
        }

        void Resume(JobDef job, int done)
        {
            Job = job;
            _index = done;
            EnsureVehicle();
            NextTask();
        }

        void EnsureVehicle()
        {
            var need = Job.vehicle;
            if (need == VehicleNeed.None || need == VehicleNeed.OnFoot || need == VehicleNeed.AnyVehicle) return;
            if (JobCar != null && JobCar.Model.role == need) return;
            ReleaseCar();
            var model = VehicleCatalog.ForNeed(need);
            if (model == null) return;
            var at = JobTaskGenerator.Workplace(Job, _s.City);
            if (at.SqrLength < 1f || V2.Distance(at, _s.Player.MapPos) > 900f) at = _s.Player.MapPos;
            JobCar = _s.SpawnVehicle(model, model.paint ?? Color.white, at);
            JobCar.JobVehicle = true;
            _carMarker = _s.Markers.Add(new V2(JobCar.transform.position.x, JobCar.transform.position.z), MarkerKind.Job, new LocText("Work vehicle", "Vehicul de serviciu"), Ui.Blue, 3f, false, false, this);
        }

        void ReleaseCar()
        {
            if (JobCar != null) JobCar.JobVehicle = false;
            JobCar = null;
            if (_carMarker != null) { _s.Markers.Remove(_carMarker); _carMarker = null; }
        }

        void NextTask()
        {
            var task = _s.NextJobTask(Job, _index, _s.Player.MapPos, out int offerId);
            if (task == null)
            {
                Task = null;
                _retry = 10f;
                _s.Toast(new LocText("No work right now. Waiting for the next order…", "Nu e de lucru acum. Se așteaptă următoarea comandă…"));
                return;
            }
            SetTask(task, offerId);
        }

        void SetTask(JobTask task, int offerId)
        {
            Task = task;
            OfferId = offerId;
            StepIndex = 0;
            TaskSeconds = 0f;
            _km = 0f;
            _qualitySum = 0f;
            _qualityCount = 0;
            _lastPos = _s.Player.Position;
            WaitingForResult = false;
            _s.Toast(task.summary);
            PlaceMarker();
        }

        void PlaceMarker()
        {
            if (_marker != null) { _s.Markers.Remove(_marker); _marker = null; }
            var step = Step;
            if (step == null) return;
            _marker = _s.Markers.Add(step.pos, MarkerKind.Job, step.label, Ui.Accent, Mathf.Max(3f, step.radius), true, true, this, 50);
        }

        void ClearMarkers()
        {
            _s.Markers.RemoveOwner(this);
            _marker = null;
            _carMarker = null;
        }

        bool NeedsVehicle(TaskStep step)
        {
            var need = Job.vehicle;
            if (need == VehicleNeed.None || need == VehicleNeed.OnFoot || need == VehicleNeed.Scooter) return false;
            return step.stopVehicle || step.kind == TaskStepKind.Stop;
        }

        public void Tick(float dt, float minutes)
        {
            if (Job == null) return;
            if (_carMarker != null && JobCar != null)
            {
                var p = JobCar.transform.position;
                _carMarker.pos = new V2(p.x, p.z);
                _carMarker.beacon = !_s.Player.InVehicle;
                if (_s.Player.Vehicle == JobCar) { _s.Markers.Remove(_carMarker); _carMarker = null; }
            }
            if (Task == null)
            {
                _retry -= dt;
                if (_retry <= 0f) NextTask();
                return;
            }
            if (WaitingForResult || _inMinigame) return;

            TaskSeconds += dt;
            var pos = _s.Player.Position;
            float moved = Vector3.Distance(new Vector3(pos.x, 0f, pos.z), new Vector3(_lastPos.x, 0f, _lastPos.z));
            if (moved < 50f) _km += moved / 1000f;
            _lastPos = pos;

            var step = Step;
            if (step == null) { Complete(); return; }
            float d = V2.Distance(_s.Player.MapPos, step.pos);
            if (d > Mathf.Max(3f, step.radius)) { WaitLeft = 0f; return; }

            if (NeedsVehicle(step))
            {
                if (!_s.Player.InVehicle) return;
                if (_s.Player.Vehicle.SpeedKmh > 6f) return;
            }

            if (step.kind == TaskStepKind.Minigame && step.minigame != Minigame.None)
            {
                if (_s.Player.InVehicle) return;
                _inMinigame = true;
                int rank = JobProgress.RankIndex(Job, _s.JobState.Record(Job.id).xp);
                GameRoot.I.Ui.Push(new MinigameScreen(_s, step.minigame, Job, rank, score =>
                {
                    _inMinigame = false;
                    _qualitySum += score;
                    _qualityCount++;
                    Advance();
                }));
                return;
            }

            if (step.waitSeconds > 0f)
            {
                if (WaitLeft <= 0f) WaitLeft = step.waitSeconds;
                WaitLeft -= dt;
                if (WaitLeft > 0f) return;
                WaitLeft = 0f;
            }
            if (step.kind == TaskStepKind.PickUp || step.kind == TaskStepKind.DropOff) GameRoot.I.Audio.Success();
            Advance();
        }

        void Advance()
        {
            StepIndex++;
            if (Step == null) Complete();
            else PlaceMarker();
        }

        /// <summary>Quality: minigame scores, minus time over the limit, minus damage to the work vehicle.</summary>
        float Quality(out bool late)
        {
            float q = _qualityCount > 0 ? _qualitySum / _qualityCount : 1f;
            late = Task.timeLimitSeconds > 0f && TaskSeconds > Task.timeLimitSeconds;
            if (late) q *= Mathf.Clamp(Task.timeLimitSeconds / TaskSeconds, 0.5f, 1f);
            if (JobCar != null && _s.Player.Vehicle == JobCar && JobCar.Health < 0.7f) q *= Mathf.Lerp(0.6f, 1f, JobCar.Health / 0.7f);
            return Mathf.Clamp01(q * _s.Save.needs.WorkFactor);
        }

        void Complete()
        {
            if (_marker != null) { _s.Markers.Remove(_marker); _marker = null; }
            float q = Quality(out bool late);
            float km = Mathf.Max(_km, Task.distanceKm * 0.6f);
            WaitingForResult = true;
            _s.TaskCompleted(Job, Task, OfferId, q, km, late);
        }

        /// <summary>The result of the last task (from the local job system or the server).</summary>
        public void OnTaskResult(TaskResult r)
        {
            if (Job == null) return;
            WaitingForResult = false;
            string money = r.tips > 0 ? $"+{r.pay} lei (+{r.tips} {Loc.T("tips", "bacșiș")})" : $"+{r.pay} lei";
            _s.Toast(r.message.IsEmpty ? new LocText(money, money) : LocText.Concat(r.message, new LocText("  " + money, "  " + money)), r.quality > 0.5f ? Ui.Good : Ui.Accent);
            _index++;
            Task = null;
            bool gigOffer = OfferId >= 0 && _s.JobState.shift == null;
            if (gigOffer) { FinishGig(); return; }
            if (_s.JobState.ShiftComplete) EndShift(false);
            else NextTask();
        }

        /// <summary>The server refused the task (someone else took it, too fast...).</summary>
        public void OnTaskRejected(LocText why)
        {
            WaitingForResult = false;
            _s.Toast(why, Ui.Bad);
            Task = null;
            if (_s.JobState.shift != null) { _retry = 6f; ClearStepMarker(); }
            else FinishGig();
        }

        void ClearStepMarker()
        {
            if (_marker != null) { _s.Markers.Remove(_marker); _marker = null; }
        }

        void FinishGig()
        {
            ClearMarkers();
            ReleaseCar();
            Job = null;
            Task = null;
            OfferId = -1;
        }

        /// <summary>Ends the shift (finished, quit early, or the job was lost).</summary>
        public void EndShift(bool early)
        {
            if (Job == null) return;
            var job = Job;
            ClearMarkers();
            if (_s.JobState.shift != null)
            {
                var summary = _s.FinishShift(job);
                if (summary.tasks > 0 || !early)
                {
                    _s.ReportStory(StoryEvent.Of(StoryEventKind.ShiftCompleted, job.id, summary.tasks));
                    GameRoot.I.Ui.Push(new ShiftSummaryScreen(_s, job, summary, early));
                }
            }
            ReleaseCar();
            Job = null;
            Task = null;
            OfferId = -1;
        }

        /// <summary>One line for the HUD.</summary>
        public string Status
        {
            get
            {
                if (Job == null) return null;
                var shift = _s.JobState.shift;
                string count = shift != null ? $" · {Mathf.Min(shift.tasksDone + 1, shift.tasksTotal)}/{shift.tasksTotal}" : "";
                if (Task == null) return Job.title.Value + count + " · " + Loc.T("waiting for work", "aștepți de lucru");
                var step = Step;
                string what = step != null ? step.label.Value : Task.summary.Value;
                if (WaitLeft > 0f) what += $" ({Mathf.CeilToInt(WaitLeft)} s)";
                else if (step != null && NeedsVehicle(step) && !_s.Player.InVehicle) what += " · " + Loc.T("get in the vehicle", "urcă în vehicul");
                string time = "";
                if (Task.timeLimitSeconds > 0f)
                {
                    float left = Task.timeLimitSeconds - TaskSeconds;
                    time = left >= 0f ? $" · {Mathf.FloorToInt(left / 60f)}:{Mathf.FloorToInt(left % 60f):00}" : " · " + Loc.T("late", "întârziere");
                }
                return Job.title.Value + count + " · " + what + time;
            }
        }
    }
}
