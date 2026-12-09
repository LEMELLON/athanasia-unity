using System;
using System.Collections.Generic;
using Athanasia.Core.Models;
using UnityEngine;
using UnityEngine.UIElements;

namespace Athanasia.UI
{
    /// <summary>
    /// Renders the 40% human vote approval banner/dialog for pending seat rejoin requests.
    /// </summary>
    public sealed class RejoinVoteDialogController
    {
        private readonly VisualElement _bannerHost;

        public event Action<string, bool> OnVoteRejoin;

        public RejoinVoteDialogController(VisualElement bannerHost)
        {
            _bannerHost = bannerHost ?? throw new ArgumentNullException(nameof(bannerHost));
        }

        public void Render(IReadOnlyList<RejoinRequest> pendingRequests, string localActorId)
        {
            _bannerHost.Clear();

            if (pendingRequests == null || pendingRequests.Count == 0)
            {
                _bannerHost.style.display = DisplayStyle.None;
                return;
            }

            _bannerHost.style.display = DisplayStyle.Flex;

            for (int i = 0; i < pendingRequests.Count; i++)
            {
                RejoinRequest req = pendingRequests[i];
                if (req == null || !string.Equals(req.Status, "pending", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string voterId = localActorId ?? string.Empty;
                bool hasApproved = req.Approvals != null && req.Approvals.Contains(voterId);
                bool hasRejected = req.Rejections != null && req.Rejections.Contains(voterId);
                bool isTargetSeat = string.Equals(voterId, req.TargetPlayerId, StringComparison.Ordinal);

                var row = new VisualElement();
                row.AddToClassList("gt-banner-row");

                var infoRow = new VisualElement();
                infoRow.style.flexDirection = FlexDirection.Row;
                infoRow.style.alignItems = Align.Center;
                infoRow.style.flexGrow = 1;

                var icon = new VisualElement();
                icon.AddToClassList("icon-16");
                icon.style.marginRight = 8;
                UiIconHelper.SetIcon(icon, "users", new Color(0.784f, 0.573f, 0.227f));
                infoRow.Add(icon);

                string requester = req.RequesterUser?.Name ?? "Player";
                int approvals = req.Approvals?.Count ?? 0;
                var msg = new Label(
                    $"{requester} wants to rejoin seat {req.TargetPlayerName} [{req.RejoinCode}] • ({approvals}/{req.RequiredApprovals} • 40% vote)");
                msg.AddToClassList("gt-banner-text");
                infoRow.Add(msg);

                row.Add(infoRow);

                if (!isTargetSeat)
                {
                    var actions = new VisualElement();
                    actions.AddToClassList("gt-banner-actions");

                    string reqId = req.RequestId;
                    var approveBtn = new Button(() => OnVoteRejoin?.Invoke(reqId, true))
                    {
                        text = hasApproved ? "Approved" : "Approve"
                    };
                    approveBtn.AddToClassList(hasApproved ? "btn-jade" : "btn-ghost");
                    approveBtn.AddToClassList("gt-banner-btn");
                    actions.Add(approveBtn);

                    var denyBtn = new Button(() => OnVoteRejoin?.Invoke(reqId, false))
                    {
                        text = hasRejected ? "Denied" : "Deny"
                    };
                    denyBtn.AddToClassList(hasRejected ? "btn-terracotta" : "btn-ghost");
                    denyBtn.AddToClassList("gt-banner-btn");
                    actions.Add(denyBtn);

                    row.Add(actions);
                }

                _bannerHost.Add(row);
            }
        }
    }
}
