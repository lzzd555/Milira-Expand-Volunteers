using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace MiliraVolunteers;

/// <summary>
/// Q1 求救信（PLAN §2.5）：ChoiceLetter 双按钮——标记遇袭地点（跳镜头）/稍后处理；
/// 均只关信，任务与地点不受影响。禁右键误删（参照 Wolfein AIPT 3741401546）。
/// </summary>
public class ChoiceLetter_Q1 : ChoiceLetter
{
    public override bool CanDismissWithRightClick => false;

    public override IEnumerable<DiaOption> Choices
    {
        get
        {
            var jump = new DiaOption("Volunteers.Q1.JumpToSite".Translate())
            {
                action = () =>
                {
                    GlobalTargetInfo target = lookTargets.TryGetPrimaryTarget();
                    if (target.IsValid)
                    {
                        CameraJumper.TryJump(target);
                    }
                    Find.LetterStack.RemoveLetter(this);
                },
                resolveTree = true,
            };

            var postpone = new DiaOption("Volunteers.Q1.Postpone".Translate())
            {
                action = () => Find.LetterStack.RemoveLetter(this),
                resolveTree = true,
            };

            yield return jump;
            yield return postpone;
        }
    }
}
