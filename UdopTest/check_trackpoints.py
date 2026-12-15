# -*- coding: utf-8 -*-
"""
检查实体刀具的跟踪点集合（CAMTrackPointCollection）到底怎么读。

用法：打开 铣焊一体.prt（有 GENERIC 实体刀具）→ NX → 文件 → 执行 → NX Open
"""

import traceback
import NXOpen
import NXOpen.CAM


def to_list(coll):
    try:
        return list(coll)
    except Exception as e:
        return ("ERR: %r" % e)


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
    setup = work.CAMSetup
    tools = []
    for g in list(setup.CAMGroupCollection):
        try:
            if "Tool" in type(g).__name__:
                tools.append(g)
        except Exception:
            pass
    p("刀具数: %d" % len(tools))
    for t in tools:
        p("刀具: %s  (%s)" % (getattr(t, "Name", "?"), type(t).__name__))
        try:
            tp = t.CAMTrackPointCollection
            p("  collection 类型: %s" % type(tp).__name__)
            if hasattr(tp, "__len__"):
                try:
                    p("  len(tp) = %d" % len(tp))
                except Exception as e:
                    p("  len(tp) 失败: %r" % e)
            r = to_list(tp)
            if isinstance(r, str):
                p("  list(tp): " + r)
            else:
                p("  list(tp) 数量: %d" % len(r))
                for x in r:
                    p("    - %s" % getattr(x, "Name", x))
            # 试试 FindObject
            for nm in ("TP_2", "TP_0", "TP_1"):
                try:
                    o = tp.FindObject(nm)
                    p("  FindObject(%s) -> %s" % (nm, o))
                except Exception as e:
                    p("  FindObject(%s) 失败: %s" % (nm, e))
            # 看看有没有别的成员能数
            names = [m for m in dir(tp) if not m.startswith("_")]
            p("  dir: %s" % ", ".join(names[:30]))
        except Exception as e:
            p("  [错误] %r" % e)
            p(traceback.format_exc())
    p("=== 完毕 ===")


try:
    main()
except Exception as e:
    try:
        NXOpen.Session.GetSession().ListingWindow.WriteLine("[异常] %r" % e)
        NXOpen.Session.GetSession().ListingWindow.WriteLine(traceback.format_exc())
    except Exception:
        pass
