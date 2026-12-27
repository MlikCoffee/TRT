# -*- coding: utf-8 -*-
"""
给 MILL_USER 工序写「参数属性」——测「参数存工序 + 重新生成带出」。

写在工序上的属性（udop() 的 Generate 会读）：
    TRT_LEN    (Real)    每条线长度 mm
    TRT_STEP   (Real)    两条线间距 mm
    TRT_PASSES (Integer) 条数

怎么用：
    1. 在 NX 里打开有 FULL-FEATURED_MACHINING 工序的部件（当前工作部件）
    2. 跑这个 .py → 给找到的工序设上面三个属性
    3. 点「生成」→ 消息框应显示 读到的属性: LEN=… STEP=… PASSES=…
    4. 改下面的 LEN/STEP/PASSES 再跑一次 → 再生成 → 刀路跟着变
    5. 保存部件、关掉重开 → 再生成 → 参数还在（=参数真的存在工序上）

改参数：直接改下面三行常量。
"""

import traceback
import NXOpen
import NXOpen.CAM

LEN = 500.0       # TRT_LEN
STEP = 0.0      # TRT_STEP
PASSES = 3       # TRT_PASSES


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
    targets = []
    for o in ops:
        try:
            nm = o.Name or ""
            tn = type(o).__name__
            if "MILL_USER" in nm.upper() or tn == "MillUserDefined":
                targets.append(o)
        except Exception:
            pass

    if not targets:
        p("[失败] 没找到 MILL_USER 工序（名字含 MILL_USER 或类型为 MillUserDefined）")
        p("  现有工序:")
        for o in ops:
            try:
                p("    %-20s %s" % (o.Name, type(o).__name__))
            except Exception:
                pass
        return

    for t in targets:
        p("工序: %s (%s)" % (t.Name, type(t).__name__))
        try:
            t.SetAttribute("TRT_LEN", LEN)
            t.SetAttribute("TRT_STEP", STEP)
            t.SetAttribute("TRT_PASSES", PASSES)
            p("  [成功] 属性已写: TRT_LEN=%s TRT_STEP=%s TRT_PASSES=%s" % (LEN, STEP, PASSES))

            # 读回来确认
            try:
                p("  读回: TRT_LEN=%s TRT_STEP=%s TRT_PASSES=%s"
                  % (t.GetRealAttribute("TRT_LEN"), t.GetRealAttribute("TRT_STEP"),
                     t.GetIntegerAttribute("TRT_PASSES")))
            except Exception as e:
                p("  [提示] 读回失败: %s" % e)
        except Exception as e:
            p("  [失败] SetAttribute: %s" % e)
            p(traceback.format_exc())

    p("=== 完毕 ===")


try:
    main()
except Exception as e:
    try:
        NXOpen.Session.GetSession().ListingWindow.WriteLine("[异常] %s" % e)
        NXOpen.Session.GetSession().ListingWindow.WriteLine(traceback.format_exc())
    except Exception:
        pass
