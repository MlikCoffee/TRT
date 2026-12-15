# -*- coding: utf-8 -*-
"""
列出当前部件里的所有 CAM 刀具（名字 / 类型 / 子类型 / 是否实体刀具 / 跟踪点）。

用法：打开含刀具的部件（比如 铣焊一体搅拌头.prt）→ NX → 文件 → 执行 → NX Open → 选这个 .py
"""

import traceback
import NXOpen
import NXOpen.CAM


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
    try:
        p("部件: " + work.FullPath)
    except Exception:
        p("部件: %s" % work.Name)

    setup = work.CAMSetup
    if setup is None:
        p("[失败] 没有 CAMSetup")
        return

    groups = to_list(setup.CAMGroupCollection)
    tools = []
    for g in groups:
        try:
            if type(g).__name__.endswith("Tool") or "Tool" in type(g).__name__:
                tools.append(g)
        except Exception:
            pass

    p("组总数: %d   刀具(按类名含 Tool): %d" % (len(groups), len(tools)))
    for t in tools:
        line = "  " + str(getattr(t, "Name", "?"))
        try:
            ty, sub = t.GetTypeAndSubtype()
            line += "   类型=%s 子类型=%s" % (ty, sub)
        except Exception as e:
            line += "   (GetTypeAndSubtype 失败: %s)" % e
        p(line)

    # 找跟踪点
    try:
        for t in tools:
            try:
                tp = t.CAMTrackPointCollection
                n = -1
                try:
                    n = len(to_list(tp))
                except Exception:
                    pass
                p("  跟踪点 %s : %s" % (getattr(t, "Name", "?"), n if n >= 0 else "（数量未知）"))
            except Exception:
                pass
    except Exception as e:
        p("[提示] 跟踪点查询失败: %s" % e)

    p("=== 完毕 ===")


try:
    main()
except Exception as e:
    try:
        NXOpen.Session.GetSession().ListingWindow.WriteLine("[异常] %s" % e)
        NXOpen.Session.GetSession().ListingWindow.WriteLine(traceback.format_exc())
    except Exception:
        pass
