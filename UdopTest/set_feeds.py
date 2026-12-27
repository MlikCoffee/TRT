# -*- coding: utf-8 -*-
"""
用 FeedsBuilder 给工序设「主轴转速 / 切削进给」。

为什么不用 UF 参数（UF_PARAM_FEED_CUT / UF_PARAM_SPINDLE_RPM）：
    实测（2026-12-15）在 MILL_USER 工序上写了，对话框里还是 0 / 250 —— 没生效。
    MillUserDefinedBuilder 本身也**没有** FeedsBuilder 属性。
    正确做法：CAMSetup.CreateFeedsBuilder([op]) → ObjectsFeedsBuilder.FeedsBuilder

⚠️ Python 绑定里这些是 @property 属性（不是方法），不要加括号：
    fb.FeedCutBuilder / fb.SpindleRpmBuilder / fb.SpindleRpmToggle
    （写成 fb.FeedCutBuilder() 会报 "…object is not callable"，已踩过）

运行：NX 内 → 文件 → 执行 → NX Open → 选这个 .py
适用：当前工作部件里名字叫 FULL-FEATURED_MACHINING 的工序（找不到就用最后一条工序）
"""

import traceback
import NXOpen
import NXOpen.CAM

OP_NAME = "FULL-FEATURED_MACHINING"
RPM = 3000.0
FEED = 1000.0


def to_list(coll):
    try:
        return list(coll)
    except Exception:
        pass
    for m in ("ToArray", "GetContents"):
        try:
            r = getattr(coll, m)()
            if r is not None:
                return list(r)
        except Exception:
            pass
    return []


def main():
    session = NXOpen.Session.GetSession()
    lw = session.ListingWindow
    lw.Open()

    def p(s):
        try:
            lw.WriteLine(str(s))
        except Exception:
            print(s)

    work = session.Parts.Work
    if work is None:
        p("[失败] 没有打开的部件")
        return

    setup = work.CAMSetup
    if setup is None:
        p("[失败] 当前部件没有 CAMSetup")
        return

    ops = to_list(setup.CAMOperationCollection)
    target = None
    for o in ops:
        try:
            if o.Name == OP_NAME:
                target = o
        except Exception:
            pass
    if target is None and ops:
        target = ops[-1]
        p("[提示] 没找到 %s，改用最后一条工序" % OP_NAME)

    if target is None:
        p("[失败] 部件里没有工序")
        return

    p("目标工序: %s  (%s)" % (target.Name, type(target).__name__))

    # ---------- 用 FeedsBuilder 改（全是属性，无括号） ----------
    b0 = setup.CreateFeedsBuilder([target])
    try:
        fb = b0.FeedsBuilder

        cut = fb.FeedCutBuilder
        p("  原: 切削=%s 单位=%s | 主轴开关=%s 主轴=%s"
          % (cut.Value, cut.Unit, fb.SpindleRpmToggle, fb.SpindleRpmBuilder.Value))

        cut.Unit = NXOpen.CAM.FeedRateUnit.PerMinute
        cut.Value = FEED

        fb.SpindleRpmToggle = 1
        fb.SpindleRpmBuilder.Value = RPM

        b0.Commit()
        p("[成功] 已写入：主轴转速 %s rpm（开关=1）、切削进给 %s mm/min" % (RPM, FEED))
    except Exception as e:
        p("[失败] 设进给/转速: %s" % e)
        p(traceback.format_exc())
    finally:
        try:
            b0.Destroy()
        except Exception:
            pass

    # ---------- 读回来确认 ----------
    try:
        b1 = setup.CreateFeedsBuilder([target])
        fb1 = b1.FeedsBuilder
        p("  读回: 切削=%s 单位=%s | 主轴开关=%s 主轴=%s"
          % (fb1.FeedCutBuilder.Value, fb1.FeedCutBuilder.Unit,
             fb1.SpindleRpmToggle, fb1.SpindleRpmBuilder.Value))
        b1.Destroy()
    except Exception as e:
        p("[提示] 读回失败: %s" % e)

    p("=== 完毕 ===")


try:
    main()
except Exception as e:
    try:
        NXOpen.Session.GetSession().ListingWindow.WriteLine("[异常] %s" % e)
        NXOpen.Session.GetSession().ListingWindow.WriteLine(traceback.format_exc())
    except Exception:
        pass
