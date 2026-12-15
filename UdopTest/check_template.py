# -*- coding: utf-8 -*-
"""
检查当前部件里 CAM 工序的「模板状态」。

用法：打开 TRT_TEST.prt（让它成为当前工作部件）→ NX → 文件 → 执行 → NX Open → 选这个 .py

输出：每条工序的 Name / 类型 / useAsTemplate（可将对象用作模板）/ createIfParentIsCreated（如果创建了父项则创建）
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
        p("[失败] 当前部件没有 CAMSetup")
        return

    ops = to_list(setup.CAMOperationCollection)
    p("工序数: %d" % len(ops))
    for o in ops:
        try:
            st = setup.GetTemplateStatus(o)
            p("  %-24s %-20s 模板=%s 父项创建=%s"
              % (o.Name, type(o).__name__, st[0], st[1]))
        except Exception as e:
            p("  %s 查询失败: %s" % (o.Name, e))

    # 顺便看组
    try:
        gs = to_list(setup.CAMGroupCollection)
        p("")
        p("组数: %d" % len(gs))
        for g in gs:
            try:
                st = setup.GetTemplateStatus(g)
                if st[0] or st[1]:
                    p("  %-24s %-18s 模板=%s 父项创建=%s" % (g.Name, type(g).__name__, st[0], st[1]))
            except Exception:
                pass
    except Exception as e:
        p("[提示] 组查询失败: %s" % e)

    p("=== 完毕 ===")


try:
    main()
except Exception as e:
    try:
        NXOpen.Session.GetSession().ListingWindow.WriteLine("[异常] %s" % e)
        NXOpen.Session.GetSession().ListingWindow.WriteLine(traceback.format_exc())
    except Exception:
        pass
