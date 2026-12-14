# -*- coding: utf-8 -*-
"""
列出 NX 的 CAM 模板类型 / 子类型（只读，不建任何东西）。

用途：确认 MILL_USER（铣削用户定义）到底在不在模板部件里、在哪个模板下。
运行：NX 内  文件 → 执行 → NX Open → 选这个 .py
"""

import traceback
import NXOpen
import NXOpen.CAM


def main():
    session = NXOpen.Session.GetSession()
    lw = session.ListingWindow
    lw.Open()

    def p(s):
        try:
            lw.WriteLine(str(s))
        except Exception:
            print(s)

    cams = session.CAMSession

    try:
        types = cams.GetTemplateTypes()
    except Exception as e:
        p("[失败] GetTemplateTypes: %s" % e)
        p(traceback.format_exc())
        return

    p("=== 模板类型（共 %d 个）===" % len(types))

    found_any = []
    for t in types:
        try:
            subs = cams.GetTemplateSubtypes(t, NXOpen.CAM.CAMSession.ObjectSubtype.Operation)
        except Exception as e:
            p("  %-22s  [子类型查询失败: %s]" % (t, e))
            continue

        subs = list(subs) if subs else []
        hits = [x for x in subs if "USER" in (x or "").upper()]
        mark = "   <<< " + ", ".join(hits) if hits else ""
        p("  %-22s  %3d 种子类型%s" % (t, len(subs), mark))

        if hits:
            found_any.append((t, hits, subs))

    p("")
    if found_any:
        p("=== 含 USER 的模板 ===")
        for (t, hits, subs) in found_any:
            p("  类型 %s:" % t)
            p("    命中: %s" % ", ".join(hits))
            p("    全部: %s" % ", ".join(subs))
    else:
        p("=== 所有模板里都没有 USER 字样的子类型 ===")

    p("=== 完毕 ===")


try:
    main()
except Exception as e:
    try:
        NXOpen.Session.GetSession().ListingWindow.WriteLine("[异常] %s" % e)
        NXOpen.Session.GetSession().ListingWindow.WriteLine(traceback.format_exc())
    except Exception:
        pass
