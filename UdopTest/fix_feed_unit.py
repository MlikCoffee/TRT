# -*- coding: utf-8 -*-
"""
诊断/修正 进给单位（对话框显示 mmpr 的问题）。

思路（来自 NXOpen 论坛）：
    fe = uf.Param.AskParamAttributes(UF_PARAM_FEED_CUT)   → 拿到该参数的名字（name）
    unit, value = op.GetFeedRate(name)                    → 读当前值+单位
    op.SetFeedRate(name, 1000.0, CAMObject.FeedRateUnit.PerMinute)  → 写值+单位

在其他电脑上的说法：
    "GetFeedRate(feedParam.name, Dub)" —— title 就是 AskParamAttributes 返回的 name

运行：在 NX 里，当前工作部件含 MILL_USER 工序（比如模板部件 TRT.prt）→ 文件 → 执行 → NX Open
"""

import traceback
import NXOpen
import NXOpen.CAM
import NXOpen.UF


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
        p("[失败] 没有 CAMSetup")
        return

    ops = to_list(setup.CAMOperationCollection)
    op = None
    for o in ops:
        try:
            if "MILL_USER" in (o.Name or "").upper() or type(o).__name__ == "MillUserDefined":
                op = o
        except Exception:
            pass
    if op is None:
        p("[失败] 没找到 MILL_USER 工序")
        return

    p("工序: %s (%s)" % (op.Name, type(op).__name__))

    # ---------- 1. 拿参数名 ----------
    uf = NXOpen.UF.UFSession.GetUFSession()
    name = None
    try:
        attr = uf.Param.AskParamAttributes(NXOpen.UF.UFConstants.UF_PARAM_FEED_CUT)
        p("AskParamAttributes 返回: %r" % (attr,))
        for cn in ("name", "Name", "title", "Title"):
            try:
                v = getattr(attr, cn)
                if v:
                    name = str(v)
                    p("  name = %s (from .%s)" % (name, cn))
                    break
            except Exception:
                pass
        if name is None:
            try:
                name = str(attr[0])
                p("  name = attr[0] = %s" % name)
            except Exception:
                pass
    except Exception as e:
        p("[失败] AskParamAttributes: %r" % e)
        p(traceback.format_exc())

    # ---------- 2. 用候选名字试 ----------
    cands = []
    if name:
        cands.append(name)
    cands += ["Cut", "cut", "FEED_CUT", "FeedCut", "Feed Cut", "切削"]

    got = False
    for nm in cands:
        try:
            unit, value = op.GetFeedRate(nm)
            p("GetFeedRate(%r) → unit=%s value=%s" % (nm, unit, value))
            got = True
            # ---------- 3. 写：值 + PerMinute ----------
            op.SetFeedRate(nm, 1000.0, NXOpen.CAM.CAMObject.FeedRateUnit.PerMinute)
            u2, v2 = op.GetFeedRate(nm)
            p("  写了 1000 + PerMinute 后读回: unit=%s value=%s" % (u2, v2))
            break
        except Exception as e:
            p("GetFeedRate(%r) 失败: %s" % (nm, e))

    if not got:
        p("[失败] 候选名字都没成功 —— 需要再看 title 怎么取")

    # ---------- 4. 也用 FeedsBuilder 看看单位（对照） ----------
    try:
        b = setup.CreateFeedsBuilder([op])
        fb = b.FeedsBuilder
        p("FeedsBuilder.FeedCutBuilder: Unit=%s Value=%s" % (fb.FeedCutBuilder.Unit, fb.FeedCutBuilder.Value))
        b.Destroy()
    except Exception as e:
        p("[提示] FeedsBuilder 读失败: %s" % e)

    p("=== 完毕 ===")


try:
    main()
except Exception as e:
    try:
        NXOpen.Session.GetSession().ListingWindow.WriteLine("[异常] %r" % e)
        NXOpen.Session.GetSession().ListingWindow.WriteLine(traceback.format_exc())
    except Exception:
        pass
