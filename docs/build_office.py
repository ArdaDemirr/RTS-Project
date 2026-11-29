"""Build Office deliverables (Word report & PowerPoint deck) from Markdown sources.

Generates:
  - docs/report/Emberfront_Report.docx from docs/report/report_draft.md
  - docs/slides/Emberfront_Slides.pptx from docs/slides/slides_outline.md

Usage:
  py -3 docs/build_office.py
"""

from __future__ import annotations

import re
from dataclasses import dataclass, field
from pathlib import Path
from typing import Iterable

from PIL import Image
from docx import Document
from docx.enum.table import WD_TABLE_ALIGNMENT, WD_ALIGN_VERTICAL
from docx.enum.text import WD_ALIGN_PARAGRAPH
from docx.oxml import OxmlElement, parse_xml
from docx.oxml.ns import nsdecls, qn
from docx.shared import Inches, Mm, Pt, RGBColor
from pptx import Presentation
from pptx.dml.color import RGBColor as PptxRGB
from pptx.enum.shapes import MSO_SHAPE
from pptx.enum.text import MSO_ANCHOR, PP_ALIGN
from pptx.util import Inches as PptxInches, Pt as PptxPt

REPO_ROOT = Path(__file__).resolve().parent.parent
EVIDENCE_DIR = REPO_ROOT / "docs" / "evidence"
AUTHORS = ["Rasul Can Çulğatay - 20250808602", "Abdurrahman Arda Demir - 20250808628"]
# 1920x1080 screenshots: crop to the readable region (AI panel) so it is legible on a slide.
SLIDE_CROPS = {
    "v2_s3_compound_question_0_tools_state_injected.png": (1290, 55, 1920, 720),
    "v2_s4_rag_plus_live_state.png": (1290, 55, 1920, 720),
    "v2_s5_schema_valid_plan_card.png": (1290, 55, 1920, 720),
    "v2_s8_fog_hidden_info_refused.png": (1290, 55, 1920, 720),
    "mp_red_vs_blue_fight.png": (300, 80, 1120, 455),
}
REPORT_MD = REPO_ROOT / "docs" / "report" / "report_draft.md"
REPORT_DOCX = REPO_ROOT / "docs" / "report" / "Emberfront_Report.docx"
SLIDES_MD = REPO_ROOT / "docs" / "slides" / "slides_outline.md"
SLIDES_PPTX = REPO_ROOT / "docs" / "slides" / "Emberfront_Slides.pptx"

IMAGE_EXTS = (".png", ".jpg", ".jpeg", ".bmp", ".gif")


# ---------------------------------------------------------------------------
# Shared Markdown / Image Helpers
# ---------------------------------------------------------------------------

_INLINE_TOKEN_RE = re.compile(r"(\*\*[^*]+\*\*|\*[^*]+\*|`[^`]+`)")
_MD_IMAGE_RE = re.compile(r"!\[([^\]]*)\]\(([^)]+)\)")
_EVIDENCE_PATH_RE = re.compile(
    r"(?:docs/evidence/)?([A-Za-z0-9_.\-]+\.(?:png|jpg|jpeg|bmp|gif))",
    re.IGNORECASE,
)


def tokenize_inline(text: str) -> list[tuple[str, str]]:
    """Split markdown text into (kind, content) tokens: plain, bold, italic, code."""
    tokens: list[tuple[str, str]] = []
    pos = 0
    for match in _INLINE_TOKEN_RE.finditer(text):
        if match.start() > pos:
            tokens.append(("plain", text[pos : match.start()]))
        raw = match.group(0)
        if raw.startswith("**") and raw.endswith("**"):
            tokens.append(("bold", raw[2:-2]))
        elif raw.startswith("*") and raw.endswith("*"):
            tokens.append(("italic", raw[1:-1]))
        elif raw.startswith("`") and raw.endswith("`"):
            tokens.append(("code", raw[1:-1]))
        pos = match.end()
    if pos < len(text):
        tokens.append(("plain", text[pos:]))
    return tokens


def resolve_evidence_images(text: str) -> tuple[list[tuple[Path, str]], list[str]]:
    """Find image references in text and check existence under docs/evidence.

    Returns (existing_images_with_captions, missing_references).
    """
    found: list[tuple[Path, str]] = []
    missing: list[str] = []
    seen_refs: set[str] = set()

    for m in _MD_IMAGE_RE.finditer(text):
        alt = m.group(1).strip()
        raw_path = m.group(2).strip()
        seen_refs.add(raw_path)
        candidate = (REPO_ROOT / raw_path) if "/" in raw_path else (EVIDENCE_DIR / raw_path)
        if not candidate.exists():
            candidate_ev = EVIDENCE_DIR / Path(raw_path).name
            if candidate_ev.exists():
                candidate = candidate_ev
        if candidate.exists() and candidate.is_file():
            found.append((candidate, alt or candidate.name))
        else:
            missing.append(raw_path)

    for m in _EVIDENCE_PATH_RE.finditer(text):
        full_match = m.group(0)
        fname = m.group(1)
        if "*" in fname or full_match in seen_refs or fname in seen_refs:
            continue
        # Skip matches that were already covered by markdown image syntax
        if any(Path(r).name == fname for r in seen_refs):
            continue
        seen_refs.add(full_match)
        candidate = EVIDENCE_DIR / fname
        if candidate.exists() and candidate.is_file():
            found.append((candidate, fname))
        else:
            missing.append(full_match)

    return found, missing


# ---------------------------------------------------------------------------
# Word (DOCX) Builder — IEEE-like Academic Style
# ---------------------------------------------------------------------------


def _set_run_font(run, font_name: str = "Times New Roman", size_pt: float = 10.5,
                  bold: bool | None = None, italic: bool | None = None,
                  color: RGBColor | None = None) -> None:
    run.font.name = font_name
    rpr = run._r.get_or_add_rPr()
    rfonts = rpr.find(qn("w:rFonts"))
    if rfonts is None:
        rfonts = OxmlElement("w:rFonts")
        rpr.insert(0, rfonts)
    rfonts.set(qn("w:ascii"), font_name)
    rfonts.set(qn("w:hAnsi"), font_name)
    rfonts.set(qn("w:cs"), font_name)
    rfonts.set(qn("w:eastAsia"), font_name)
    run.font.size = Pt(size_pt)
    if bold is not None:
        run.bold = bold
    if italic is not None:
        run.italic = italic
    if color is not None:
        run.font.color.rgb = color


def _add_formatted_runs(paragraph, text: str, base_size_pt: float = 10.5,
                        base_bold: bool = False, base_italic: bool = False,
                        base_color: RGBColor = RGBColor(0x11, 0x11, 0x11),
                        code_size_pt: float | None = None) -> None:
    c_size = code_size_pt if code_size_pt is not None else max(8.0, base_size_pt - 1.0)
    for kind, content in tokenize_inline(text):
        if not content:
            continue
        run = paragraph.add_run(content)
        if kind == "code":
            _set_run_font(
                run,
                font_name="Courier New",
                size_pt=c_size,
                bold=base_bold,
                italic=False,
                color=RGBColor(0x1E, 0x29, 0x3B),
            )
        elif kind == "bold":
            _set_run_font(
                run,
                font_name="Times New Roman",
                size_pt=base_size_pt,
                bold=True,
                italic=base_italic,
                color=base_color,
            )
        elif kind == "italic":
            _set_run_font(
                run,
                font_name="Times New Roman",
                size_pt=base_size_pt,
                bold=base_bold,
                italic=True,
                color=base_color,
            )
        else:
            _set_run_font(
                run,
                font_name="Times New Roman",
                size_pt=base_size_pt,
                bold=base_bold,
                italic=base_italic,
                color=base_color,
            )


def _set_paragraph_bottom_border(paragraph, color_hex: str = "1E293B", sz: str = "6") -> None:
    ppr = paragraph._p.get_or_add_pPr()
    pbdr = parse_xml(
        f'<w:pBdr {nsdecls("w")}>'
        f'  <w:bottom w:val="single" w:sz="{sz}" w:space="3" w:color="{color_hex}"/>'
        f"</w:pBdr>"
    )
    ppr.append(pbdr)


def _set_paragraph_box(paragraph, fill_hex: str = "F8FAFC", left_hex: str = "334155",
                       left_sz: str = "18", border_hex: str | None = None) -> None:
    ppr = paragraph._p.get_or_add_pPr()
    shd = parse_xml(f'<w:shd {nsdecls("w")} w:fill="{fill_hex}"/>')
    ppr.append(shd)
    if border_hex:
        pbdr = parse_xml(
            f'<w:pBdr {nsdecls("w")}>'
            f'  <w:top w:val="single" w:sz="4" w:space="4" w:color="{border_hex}"/>'
            f'  <w:left w:val="single" w:sz="4" w:space="6" w:color="{border_hex}"/>'
            f'  <w:bottom w:val="single" w:sz="4" w:space="4" w:color="{border_hex}"/>'
            f'  <w:right w:val="single" w:sz="4" w:space="6" w:color="{border_hex}"/>'
            f"</w:pBdr>"
        )
    else:
        pbdr = parse_xml(
            f'<w:pBdr {nsdecls("w")}>'
            f'  <w:left w:val="single" w:sz="{left_sz}" w:space="8" w:color="{left_hex}"/>'
            f"</w:pBdr>"
        )
    ppr.append(pbdr)


def _add_page_number_footer(section) -> None:
    footer = section.footer
    p = footer.paragraphs[0]
    p.alignment = WD_ALIGN_PARAGRAPH.CENTER
    r1 = p.add_run("Emberfront — CSE-377 Term Project   |   Page ")
    _set_run_font(r1, size_pt=9.0, color=RGBColor(0x55, 0x55, 0x55))

    for field_name in ("PAGE",):
        fld = parse_xml(
            f'<w:fldSimple {nsdecls("w")} w:instr="{field_name}">'
            f'  <w:r><w:rPr><w:rFonts w:ascii="Times New Roman" w:hAnsi="Times New Roman"/>'
            f'  <w:sz w:val="18"/><w:color w:val="555555"/></w:rPr><w:t>1</w:t></w:r>'
            f"</w:fldSimple>"
        )
        p._p.append(fld)

    r2 = p.add_run(" of ")
    _set_run_font(r2, size_pt=9.0, color=RGBColor(0x55, 0x55, 0x55))

    fld_numpages = parse_xml(
        f'<w:fldSimple {nsdecls("w")} w:instr="NUMPAGES">'
        f'  <w:r><w:rPr><w:rFonts w:ascii="Times New Roman" w:hAnsi="Times New Roman"/>'
        f'  <w:sz w:val="18"/><w:color w:val="555555"/></w:rPr><w:t>1</w:t></w:r>'
        f"</w:fldSimple>"
    )
    p._p.append(fld_numpages)


def _style_academic_table(table, col_widths_in: list[float], font_pt: float) -> None:
    table.alignment = WD_TABLE_ALIGNMENT.CENTER
    table.autofit = False

    tbl_pr = table._tbl.tblPr
    borders = parse_xml(
        f'<w:tblBorders {nsdecls("w")}>'
        f'  <w:top w:val="single" w:sz="12" w:space="0" w:color="0F172A"/>'
        f'  <w:bottom w:val="single" w:sz="12" w:space="0" w:color="0F172A"/>'
        f'  <w:insideH w:val="single" w:sz="4" w:space="0" w:color="CBD5E1"/>'
        f'  <w:left w:val="none"/>'
        f'  <w:right w:val="none"/>'
        f'  <w:insideV w:val="none"/>'
        f"</w:tblBorders>"
    )
    tbl_pr.append(borders)

    for r_idx, row in enumerate(table.rows):
        tr_pr = row._tr.get_or_add_trPr()
        tr_pr.append(OxmlElement("w:cantSplit"))
        if r_idx == 0:
            tr_pr.append(OxmlElement("w:tblHeader"))

        for c_idx, cell in enumerate(row.cells):
            cell.width = Inches(col_widths_in[c_idx])
            cell.vertical_alignment = WD_ALIGN_VERTICAL.TOP
            tc_pr = cell._tc.get_or_add_tcPr()

            # Cell padding
            mar = parse_xml(
                f'<w:tcMar {nsdecls("w")}>'
                f'  <w:top w:w="55" w:type="dxa"/>'
                f'  <w:bottom w:w="55" w:type="dxa"/>'
                f'  <w:left w:w="70" w:type="dxa"/>'
                f'  <w:right w:w="70" w:type="dxa"/>'
                f"</w:tcMar>"
            )
            tc_pr.append(mar)

            if r_idx == 0:
                tc_pr.append(parse_xml(f'<w:shd {nsdecls("w")} w:fill="EEF2F6"/>'))
                tc_pr.append(
                    parse_xml(
                        f'<w:tcBorders {nsdecls("w")}>'
                        f'  <w:bottom w:val="single" w:sz="8" w:space="0" w:color="1E293B"/>'
                        f"</w:tcBorders>"
                    )
                )
            elif r_idx % 2 == 0:
                tc_pr.append(parse_xml(f'<w:shd {nsdecls("w")} w:fill="F8FAFC"/>'))


def _parse_md_table_row(line: str) -> list[str]:
    stripped = line.strip()
    if stripped.startswith("|"):
        stripped = stripped[1:]
    if stripped.endswith("|"):
        stripped = stripped[:-1]
    return [cell.strip() for cell in stripped.split("|")]


def _is_separator_row(cells: Iterable[str]) -> bool:
    return all(re.fullmatch(r":?-{3,}:?", c.strip()) for c in cells if c.strip() != "")


def _compute_col_widths(headers: list[str], rows: list[list[str]], total_width_in: float) -> list[float]:
    n = len(headers)
    if n == 4:
        # Custom well-balanced proportions for the 9-tool MCP table
        ratios = [0.22, 0.19, 0.37, 0.22]
        return [total_width_in * r for r in ratios]
    if n == 8:
        # Custom proportions for the 8-column Validation Rounds table
        ratios = [0.11, 0.13, 0.13, 0.10, 0.08, 0.09, 0.07, 0.29]
        return [total_width_in * r for r in ratios]

    weights: list[float] = []
    for i in range(n):
        col_lens = [len(headers[i])] + [len(r[i]) if i < len(r) else 0 for r in rows]
        avg_len = sum(col_lens) / max(1, len(col_lens))
        weights.append(max(8.0, min(60.0, avg_len)))
    total_w = sum(weights)
    return [total_width_in * (w / total_w) for w in weights]


def build_report_docx() -> dict:
    raw_lines = REPORT_MD.read_text(encoding="utf-8").splitlines()

    doc = Document()
    section = doc.sections[0]
    section.page_width = Mm(210)
    section.page_height = Mm(297)
    section.top_margin = Mm(19)
    section.bottom_margin = Mm(19)
    section.left_margin = Mm(18)
    section.right_margin = Mm(18)
    usable_width_in = (210 - 36) / 25.4  # ~6.85 in

    normal_style = doc.styles["Normal"]
    normal_style.font.name = "Times New Roman"
    normal_style.font.size = Pt(10.5)
    normal_style.font.color.rgb = RGBColor(0x11, 0x11, 0x11)

    _add_page_number_footer(section)

    embedded_images: list[str] = []
    missing_images: list[str] = []
    table_count = 0
    figure_counter = 0

    def maybe_embed_figures_for_text(text_line: str) -> None:
        nonlocal figure_counter
        found, missing = resolve_evidence_images(text_line)
        for m in missing:
            if m not in missing_images:
                missing_images.append(m)
        for img_path, caption in found:
            figure_counter += 1
            embedded_images.append(str(img_path.relative_to(REPO_ROOT)))
            p_img = doc.add_paragraph()
            p_img.alignment = WD_ALIGN_PARAGRAPH.CENTER
            p_img.paragraph_format.space_before = Pt(6)
            p_img.paragraph_format.space_after = Pt(2)
            p_img.paragraph_format.keep_with_next = True
            with Image.open(img_path) as im:
                w_px, h_px = im.size
            max_w = min(usable_width_in * 0.92, 6.0)
            p_img.add_run().add_picture(str(img_path), width=Inches(max_w))

            p_cap = doc.add_paragraph()
            p_cap.alignment = WD_ALIGN_PARAGRAPH.CENTER
            p_cap.paragraph_format.space_after = Pt(6)
            r_cap = p_cap.add_run(f"Fig. {figure_counter}. {caption}")
            _set_run_font(r_cap, size_pt=9.0, italic=True, color=RGBColor(0x33, 0x41, 0x55))

    i = 0
    in_header_block = True
    in_references = False

    while i < len(raw_lines):
        line = raw_lines[i]
        stripped = line.strip()

        # Skip blank lines
        if not stripped:
            i += 1
            continue

        # Horizontal rules
        if stripped == "---":
            if in_header_block:
                in_header_block = False
                p_rule = doc.add_paragraph()
                p_rule.paragraph_format.space_before = Pt(2)
                p_rule.paragraph_format.space_after = Pt(6)
                _set_paragraph_bottom_border(p_rule, color_hex="94A3B8", sz="6")
            i += 1
            continue

        # Title (# ...)
        if stripped.startswith("# ") and not stripped.startswith("## "):
            title_text = stripped[2:].strip()
            p = doc.add_paragraph()
            p.alignment = WD_ALIGN_PARAGRAPH.CENTER
            p.paragraph_format.space_before = Pt(0)
            p.paragraph_format.space_after = Pt(6)
            p.paragraph_format.line_spacing = 1.1
            _add_formatted_runs(p, title_text, base_size_pt=18.0, base_bold=True,
                                base_color=RGBColor(0x0F, 0x17, 0x2A))
            i += 1
            continue

        # Header block (Author placeholder + affiliation + date)
        if in_header_block:
            p = doc.add_paragraph()
            p.alignment = WD_ALIGN_PARAGRAPH.CENTER
            p.paragraph_format.space_before = Pt(0)
            p.paragraph_format.space_after = Pt(2)
            if "Author 1" in stripped:
                _add_formatted_runs(p, "   ·   ".join(AUTHORS), base_size_pt=11.0, base_bold=True)
            elif stripped.startswith("Term Project"):
                _add_formatted_runs(p, stripped, base_size_pt=9.5, base_italic=True,
                                    base_color=RGBColor(0x47, 0x55, 0x69))
            else:
                _add_formatted_runs(p, stripped, base_size_pt=10.0)
            i += 1
            continue

        # Section heading (## ...)
        if stripped.startswith("## "):
            heading_text = stripped[3:].strip()
            in_references = heading_text.lower() == "references"
            p = doc.add_paragraph()
            p.paragraph_format.keep_with_next = True
            p.paragraph_format.space_before = Pt(11)
            p.paragraph_format.space_after = Pt(4)
            if heading_text.lower() == "abstract":
                p.alignment = WD_ALIGN_PARAGRAPH.LEFT
                _add_formatted_runs(p, heading_text, base_size_pt=12.0, base_bold=True,
                                    base_color=RGBColor(0x0F, 0x17, 0x2A))
                _set_paragraph_bottom_border(p, color_hex="CBD5E1", sz="4")
            else:
                _add_formatted_runs(p, heading_text, base_size_pt=12.5, base_bold=True,
                                    base_color=RGBColor(0x0F, 0x17, 0x2A))
                _set_paragraph_bottom_border(p, color_hex="CBD5E1", sz="4")
            i += 1
            continue

        # Subsection heading (### ...)
        if stripped.startswith("### "):
            sub_text = stripped[4:].strip()
            p = doc.add_paragraph()
            p.paragraph_format.keep_with_next = True
            p.paragraph_format.space_before = Pt(8)
            p.paragraph_format.space_after = Pt(3)
            _add_formatted_runs(p, sub_text, base_size_pt=11.0, base_bold=True, base_italic=True,
                                base_color=RGBColor(0x1E, 0x29, 0x3B))
            i += 1
            continue

        # Fenced code blocks (mermaid / json / etc.)
        if stripped.startswith("```"):
            lang = stripped[3:].strip()
            code_lines: list[str] = []
            i += 1
            while i < len(raw_lines) and not raw_lines[i].strip().startswith("```"):
                code_lines.append(raw_lines[i])
                i += 1
            i += 1  # consume closing ```

            if lang:
                p_lbl = doc.add_paragraph()
                p_lbl.paragraph_format.keep_with_next = True
                p_lbl.paragraph_format.space_before = Pt(5)
                p_lbl.paragraph_format.space_after = Pt(1)
                r_lbl = p_lbl.add_run(f"[{lang.upper()} Specification]")
                _set_run_font(r_lbl, size_pt=8.5, bold=True, italic=True,
                              color=RGBColor(0x47, 0x55, 0x69))

            p_code = doc.add_paragraph()
            p_code.paragraph_format.space_before = Pt(2)
            p_code.paragraph_format.space_after = Pt(6)
            p_code.paragraph_format.left_indent = Inches(0.15)
            p_code.paragraph_format.right_indent = Inches(0.15)
            p_code.paragraph_format.line_spacing = 1.05
            _set_paragraph_box(p_code, fill_hex="F8FAFC", border_hex="CBD5E1")
            r_code = p_code.add_run("\n".join(code_lines))
            _set_run_font(r_code, font_name="Courier New", size_pt=8.0,
                          color=RGBColor(0x1E, 0x29, 0x3B))
            continue

        # Markdown Table
        if stripped.startswith("|") and i + 1 < len(raw_lines) and raw_lines[i + 1].strip().startswith("|"):
            header_cells = _parse_md_table_row(stripped)
            sep_cells = _parse_md_table_row(raw_lines[i + 1])
            if _is_separator_row(sep_cells):
                i += 2
                body_rows: list[list[str]] = []
                while i < len(raw_lines) and raw_lines[i].strip().startswith("|"):
                    body_rows.append(_parse_md_table_row(raw_lines[i]))
                    i += 1

                num_cols = len(header_cells)
                font_pt = 8.0 if num_cols >= 6 else 8.8
                col_widths = _compute_col_widths(header_cells, body_rows, usable_width_in)

                table = doc.add_table(rows=1 + len(body_rows), cols=num_cols)
                for c_idx, h_text in enumerate(header_cells):
                    p_cell = table.rows[0].cells[c_idx].paragraphs[0]
                    p_cell.paragraph_format.space_before = Pt(0)
                    p_cell.paragraph_format.space_after = Pt(0)
                    p_cell.paragraph_format.line_spacing = 1.05
                    _add_formatted_runs(p_cell, h_text, base_size_pt=font_pt, base_bold=True,
                                        base_color=RGBColor(0x0F, 0x17, 0x2A),
                                        code_size_pt=font_pt - 0.5)

                for r_idx, row_cells in enumerate(body_rows, start=1):
                    for c_idx in range(num_cols):
                        val = row_cells[c_idx] if c_idx < len(row_cells) else ""
                        p_cell = table.rows[r_idx].cells[c_idx].paragraphs[0]
                        p_cell.paragraph_format.space_before = Pt(0)
                        p_cell.paragraph_format.space_after = Pt(0)
                        p_cell.paragraph_format.line_spacing = 1.05
                        _add_formatted_runs(p_cell, val, base_size_pt=font_pt,
                                            code_size_pt=font_pt - 0.5)

                _style_academic_table(table, col_widths, font_pt)
                table_count += 1

                p_sp = doc.add_paragraph()
                p_sp.paragraph_format.space_before = Pt(0)
                p_sp.paragraph_format.space_after = Pt(4)
                continue

        # Blockquote (> ...)
        if stripped.startswith("> "):
            quote_lines = []
            while i < len(raw_lines) and raw_lines[i].strip().startswith("> "):
                quote_lines.append(raw_lines[i].strip()[2:].strip())
                i += 1
            p_q = doc.add_paragraph()
            p_q.alignment = WD_ALIGN_PARAGRAPH.JUSTIFY
            p_q.paragraph_format.left_indent = Inches(0.25)
            p_q.paragraph_format.right_indent = Inches(0.15)
            p_q.paragraph_format.space_before = Pt(4)
            p_q.paragraph_format.space_after = Pt(6)
            p_q.paragraph_format.line_spacing = 1.12
            _set_paragraph_box(p_q, fill_hex="F8FAFC", left_hex="475569", left_sz="16")
            _add_formatted_runs(p_q, " ".join(quote_lines), base_size_pt=10.0)
            continue

        # Bullet list (- ... or * ...)
        if re.match(r"^[-*]\s+", stripped):
            item_text = re.sub(r"^[-*]\s+", "", stripped)
            p_li = doc.add_paragraph()
            p_li.alignment = WD_ALIGN_PARAGRAPH.JUSTIFY
            p_li.paragraph_format.left_indent = Inches(0.25)
            p_li.paragraph_format.first_line_indent = Inches(-0.15)
            p_li.paragraph_format.space_before = Pt(0)
            p_li.paragraph_format.space_after = Pt(3)
            p_li.paragraph_format.line_spacing = 1.13
            r_bul = p_li.add_run("•  ")
            _set_run_font(r_bul, size_pt=10.5, bold=True)
            _add_formatted_runs(p_li, item_text, base_size_pt=10.5)
            maybe_embed_figures_for_text(item_text)
            i += 1
            continue

        # Numbered list (1. ...)
        num_match = re.match(r"^(\d+\.)\s+(.*)$", stripped)
        if num_match:
            num_prefix = num_match.group(1)
            item_text = num_match.group(2)
            p_num = doc.add_paragraph()
            p_num.alignment = WD_ALIGN_PARAGRAPH.JUSTIFY
            p_num.paragraph_format.left_indent = Inches(0.28)
            p_num.paragraph_format.first_line_indent = Inches(-0.22)
            p_num.paragraph_format.space_before = Pt(0)
            p_num.paragraph_format.space_after = Pt(3)
            p_num.paragraph_format.line_spacing = 1.13
            font_sz = 10.0 if in_references else 10.5
            r_n = p_num.add_run(f"{num_prefix} ")
            _set_run_font(r_n, size_pt=font_sz, bold=not in_references)
            _add_formatted_runs(p_num, item_text, base_size_pt=font_sz)
            maybe_embed_figures_for_text(item_text)
            i += 1
            continue

        # Standalone image line
        if _MD_IMAGE_RE.fullmatch(stripped):
            maybe_embed_figures_for_text(stripped)
            i += 1
            continue

        # Regular paragraph
        p_body = doc.add_paragraph()
        p_body.alignment = WD_ALIGN_PARAGRAPH.JUSTIFY
        p_body.paragraph_format.space_before = Pt(0)
        p_body.paragraph_format.space_after = Pt(5)
        p_body.paragraph_format.line_spacing = 1.15
        _add_formatted_runs(p_body, stripped, base_size_pt=10.5)
        maybe_embed_figures_for_text(stripped)
        i += 1

    REPORT_DOCX.parent.mkdir(parents=True, exist_ok=True)
    doc.save(str(REPORT_DOCX))
    return {
        "output": str(REPORT_DOCX.relative_to(REPO_ROOT)),
        "tables": table_count,
        "embedded_images": embedded_images,
        "missing_images": missing_images,
    }


# ---------------------------------------------------------------------------
# PowerPoint (PPTX) Builder — Clean Dark Readable Theme
# ---------------------------------------------------------------------------


@dataclass
class SlideBullet:
    text: str
    level: int = 0


@dataclass
class SlideSpec:
    number: int
    title: str
    bullets: list[SlideBullet] = field(default_factory=list)
    visual_hint: str = ""
    speaker_notes: str = ""


def parse_slides_outline(md_text: str) -> list[SlideSpec]:
    slides: list[SlideSpec] = []
    current: SlideSpec | None = None
    slide_hdr_re = re.compile(r"^##\s+Slide\s+(\d+)\s*:\s*(.+)$")

    for line in md_text.splitlines():
        hdr_m = slide_hdr_re.match(line.strip())
        if hdr_m:
            if current is not None:
                slides.append(current)
            current = SlideSpec(number=int(hdr_m.group(1)), title=hdr_m.group(2).strip())
            continue

        if current is None:
            continue

        stripped = line.strip()
        if not stripped or stripped == "---":
            continue

        # Check indented sub-bullet
        indent_m = re.match(r"^(\s+)[-*]\s+(.+)$", line)
        if indent_m:
            current.bullets.append(SlideBullet(text=indent_m.group(2).strip(), level=1))
            continue

        # Top-level bullet
        top_m = re.match(r"^[-*]\s+(.+)$", stripped)
        if top_m:
            content = top_m.group(1).strip()
            if content.startswith("**Suggested Visual:**"):
                current.visual_hint = content.replace("**Suggested Visual:**", "", 1).strip()
            elif content.startswith("**Speaker Notes (TR):**"):
                current.speaker_notes = content.replace("**Speaker Notes (TR):**", "", 1).strip()
            else:
                current.bullets.append(SlideBullet(text=content, level=0))

    if current is not None:
        slides.append(current)
    return slides


# Dark theme palette
BG_DARK = PptxRGB(0x0F, 0x17, 0x2A)       # Deep Slate Navy
CARD_FILL = PptxRGB(0x1E, 0x29, 0x3B)     # Slate 800
CARD_BORDER = PptxRGB(0x33, 0x41, 0x55)   # Slate 700
ACCENT_EMBER = PptxRGB(0xF5, 0x9E, 0x0B)  # Amber / Ember
ACCENT_SKY = PptxRGB(0x38, 0xBD, 0xF8)    # Sky Blue
TEXT_PRIMARY = PptxRGB(0xF8, 0xFA, 0xFC)  # Slate 50
TEXT_BODY = PptxRGB(0xE2, 0xE8, 0xF0)     # Slate 200
TEXT_MUTED = PptxRGB(0x94, 0xA3, 0xB8)    # Slate 400


def _set_slide_bg(slide, color: PptxRGB) -> None:
    bg = slide.background
    fill = bg.fill
    fill.solid()
    fill.fore_color.rgb = color


def _add_rect(slide, left_in: float, top_in: float, width_in: float, height_in: float,
              fill_color: PptxRGB, border_color: PptxRGB | None = None,
              rounded: bool = False):
    shape_type = MSO_SHAPE.ROUNDED_RECTANGLE if rounded else MSO_SHAPE.RECTANGLE
    shape = slide.shapes.add_shape(
        shape_type,
        PptxInches(left_in),
        PptxInches(top_in),
        PptxInches(width_in),
        PptxInches(height_in),
    )
    shape.fill.solid()
    shape.fill.fore_color.rgb = fill_color
    if border_color is not None:
        shape.line.color.rgb = border_color
        shape.line.width = PptxPt(1)
    else:
        shape.line.fill.background()
    if rounded and shape.adjustments:
        shape.adjustments[0] = 0.03
    return shape


def _add_pptx_formatted_runs(p, text: str, font_pt: float,
                             default_color: PptxRGB = TEXT_BODY,
                             bold_color: PptxRGB = ACCENT_SKY,
                             code_color: PptxRGB = PptxRGB(0xFD, 0xE6, 0x8A)) -> None:
    for kind, content in tokenize_inline(text):
        if not content:
            continue
        run = p.add_run()
        run.text = content
        if kind == "code":
            run.font.name = "Consolas"
            run.font.size = PptxPt(max(10.5, font_pt - 1.5))
            run.font.color.rgb = code_color
        elif kind == "bold":
            run.font.name = "Calibri"
            run.font.size = PptxPt(font_pt)
            run.font.bold = True
            run.font.color.rgb = bold_color
        elif kind == "italic":
            run.font.name = "Calibri"
            run.font.size = PptxPt(font_pt)
            run.font.italic = True
            run.font.color.rgb = default_color
        else:
            run.font.name = "Calibri"
            run.font.size = PptxPt(font_pt)
            run.font.color.rgb = default_color


def _populate_bullets(tf, bullets: list[SlideBullet], has_image: bool) -> None:
    tf.word_wrap = True
    tf.margin_left = PptxInches(0.18)
    tf.margin_right = PptxInches(0.18)
    tf.margin_top = PptxInches(0.14)
    tf.margin_bottom = PptxInches(0.12)

    total_chars = sum(len(b.text) for b in bullets)
    sub_count = sum(1 for b in bullets if b.level > 0)

    if has_image:
        main_pt = 15.0 if total_chars < 520 else 13.5
        sub_pt = 13.0
    else:
        if sub_count >= 4 or total_chars > 750:
            main_pt = 14.5
            sub_pt = 12.5
        elif total_chars > 580:
            main_pt = 16.0
            sub_pt = 13.5
        else:
            main_pt = 17.5
            sub_pt = 14.5

    for idx, b in enumerate(bullets):
        p = tf.paragraphs[0] if idx == 0 else tf.add_paragraph()
        p.alignment = PP_ALIGN.LEFT
        if b.level == 0:
            p.space_before = PptxPt(0 if idx == 0 else (7 if total_chars > 650 else 10))
            p.space_after = PptxPt(2)
            p.line_spacing = 1.15
            r_bul = p.add_run()
            r_bul.text = "▸  "
            r_bul.font.name = "Calibri"
            r_bul.font.size = PptxPt(main_pt)
            r_bul.font.bold = True
            r_bul.font.color.rgb = ACCENT_EMBER
            _add_pptx_formatted_runs(p, b.text, font_pt=main_pt)
        else:
            p.space_before = PptxPt(2)
            p.space_after = PptxPt(1)
            p.line_spacing = 1.12
            r_ind = p.add_run()
            r_ind.text = "      •  "
            r_ind.font.name = "Calibri"
            r_ind.font.size = PptxPt(sub_pt)
            r_ind.font.color.rgb = TEXT_MUTED
            _add_pptx_formatted_runs(p, b.text, font_pt=sub_pt,
                                     default_color=TEXT_BODY, bold_color=TEXT_PRIMARY)


def build_slides_pptx() -> dict:
    md_text = SLIDES_MD.read_text(encoding="utf-8")
    specs = parse_slides_outline(md_text)

    prs = Presentation()
    prs.slide_width = PptxInches(13.333)
    prs.slide_height = PptxInches(7.5)
    blank_layout = prs.slide_layouts[6]

    total_slides = len(specs)
    embedded_images: list[dict] = []
    missing_images: list[dict] = []

    for spec in specs:
        slide = prs.slides.add_slide(blank_layout)
        _set_slide_bg(slide, BG_DARK)

        # Look for image paths in visual_hint and bullets (e.g. Slide 2, Slide 5)
        search_corpus = spec.visual_hint + "\n" + "\n".join(b.text for b in spec.bullets)
        found_imgs, miss_imgs = resolve_evidence_images(search_corpus)
        for m in miss_imgs:
            missing_images.append({"slide": spec.number, "ref": m})

        if spec.number == 1:
            # Hero Title Slide layout
            _add_rect(slide, 0.0, 0.0, 0.22, 7.5, ACCENT_EMBER)
            _add_rect(slide, 0.22, 0.0, 0.06, 7.5, ACCENT_SKY)

            # Top tag
            tag_box = slide.shapes.add_textbox(PptxInches(0.85), PptxInches(0.55),
                                               PptxInches(11.6), PptxInches(0.45))
            p_tag = tag_box.text_frame.paragraphs[0]
            r_tag = p_tag.add_run()
            r_tag.text = "CSE-377 GAME PROGRAMMING  ·  TERM PROJECT ORAL DEFENSE"
            r_tag.font.name = "Calibri"
            r_tag.font.size = PptxPt(13)
            r_tag.font.bold = True
            r_tag.font.color.rgb = ACCENT_EMBER

            # Main Title
            title_box = slide.shapes.add_textbox(PptxInches(0.85), PptxInches(1.1),
                                                 PptxInches(11.6), PptxInches(1.2))
            tf_t = title_box.text_frame
            tf_t.word_wrap = True
            p_t = tf_t.paragraphs[0]
            r_t = p_t.add_run()
            r_t.text = spec.title
            r_t.font.name = "Calibri"
            r_t.font.size = PptxPt(40)
            r_t.font.bold = True
            r_t.font.color.rgb = TEXT_PRIMARY

            # Authors
            a_box = slide.shapes.add_textbox(PptxInches(0.85), PptxInches(2.3),
                                             PptxInches(11.6), PptxInches(0.5))
            r_a = a_box.text_frame.paragraphs[0].add_run()
            r_a.text = "   ·   ".join(AUTHORS)
            r_a.font.name = "Calibri"
            r_a.font.size = PptxPt(18)
            r_a.font.color.rgb = ACCENT_SKY

            # Accent divider
            _add_rect(slide, 0.85, 2.9, 2.4, 0.06, ACCENT_SKY)

            # Overview card for Slide 1 bullets
            card = _add_rect(slide, 0.85, 3.15, 11.6, 3.5, CARD_FILL, CARD_BORDER, rounded=True)
            card.text_frame.vertical_anchor = MSO_ANCHOR.MIDDLE
            _populate_bullets(card.text_frame, spec.bullets, has_image=False)

        else:
            # Standard Content Slide
            # Top accent strip
            _add_rect(slide, 0.0, 0.0, 13.333, 0.08, ACCENT_EMBER)

            # Slide pill badge
            badge = _add_rect(slide, 0.6, 0.34, 1.35, 0.34, CARD_FILL, ACCENT_SKY, rounded=True)
            tf_b = badge.text_frame
            tf_b.vertical_anchor = MSO_ANCHOR.MIDDLE
            p_b = tf_b.paragraphs[0]
            p_b.alignment = PP_ALIGN.CENTER
            r_b = p_b.add_run()
            r_b.text = f"SLIDE {spec.number:02d} / {total_slides:02d}"
            r_b.font.name = "Calibri"
            r_b.font.size = PptxPt(10.5)
            r_b.font.bold = True
            r_b.font.color.rgb = ACCENT_SKY

            # Slide Title
            t_box = slide.shapes.add_textbox(PptxInches(2.1), PptxInches(0.26),
                                             PptxInches(10.65), PptxInches(0.65))
            tf_title = t_box.text_frame
            tf_title.word_wrap = True
            p_title = tf_title.paragraphs[0]
            r_title = p_title.add_run()
            r_title.text = spec.title
            r_title.font.name = "Calibri"
            r_title.font.size = PptxPt(26)
            r_title.font.bold = True
            r_title.font.color.rgb = TEXT_PRIMARY

            # Header underline
            _add_rect(slide, 0.6, 0.98, 12.13, 0.025, CARD_BORDER)

            has_img = len(found_imgs) > 0
            if has_img:
                # Two-column layout: Left bullets, Right screenshot frame
                left_card = _add_rect(slide, 0.6, 1.22, 4.95, 5.55, CARD_FILL, CARD_BORDER, rounded=True)
                left_card.text_frame.vertical_anchor = MSO_ANCHOR.TOP
                _populate_bullets(left_card.text_frame, spec.bullets, has_image=True)

                img_path, caption = found_imgs[0]
                embedded_images.append({"slide": spec.number, "image": str(img_path.relative_to(REPO_ROOT))})
                _add_rect(slide, 5.7, 1.22, 7.03, 5.55, CARD_FILL, CARD_BORDER, rounded=True)

                crop = SLIDE_CROPS.get(img_path.name)
                if crop:
                    tmp_dir = REPO_ROOT / "Temp_slide_crops"
                    tmp_dir.mkdir(exist_ok=True)
                    cropped = tmp_dir / img_path.name
                    with Image.open(img_path) as im:
                        im.crop(crop).save(cropped)
                    pic_path = cropped
                else:
                    pic_path = img_path
                with Image.open(pic_path) as im:
                    w_px, h_px = im.size
                aspect = w_px / max(1, h_px)

                max_w = 6.75
                max_h = 4.75
                if max_w / aspect <= max_h:
                    draw_w = max_w
                    draw_h = max_w / aspect
                else:
                    draw_h = max_h
                    draw_w = max_h * aspect

                img_x = 5.7 + (7.03 - draw_w) / 2.0
                img_y = 1.35 + (4.75 - draw_h) / 2.0
                slide.shapes.add_picture(
                    str(pic_path),
                    PptxInches(img_x),
                    PptxInches(img_y),
                    width=PptxInches(draw_w),
                    height=PptxInches(draw_h),
                )

                cap_box = slide.shapes.add_textbox(PptxInches(5.85), PptxInches(6.2),
                                                   PptxInches(6.73), PptxInches(0.45))
                tf_cap = cap_box.text_frame
                tf_cap.word_wrap = True
                p_cap = tf_cap.paragraphs[0]
                p_cap.alignment = PP_ALIGN.CENTER
                r_cap = p_cap.add_run()
                r_cap.text = f"Evidence: {caption}"
                r_cap.font.name = "Consolas"
                r_cap.font.size = PptxPt(10.5)
                r_cap.font.color.rgb = TEXT_MUTED
            else:
                # Single wide card layout
                main_card = _add_rect(slide, 0.6, 1.22, 12.13, 5.55, CARD_FILL, CARD_BORDER, rounded=True)
                main_card.text_frame.vertical_anchor = MSO_ANCHOR.TOP
                _populate_bullets(main_card.text_frame, spec.bullets, has_image=False)

        # Footer
        f_box = slide.shapes.add_textbox(PptxInches(0.6), PptxInches(6.95),
                                         PptxInches(12.13), PptxInches(0.35))
        p_f = f_box.text_frame.paragraphs[0]
        p_f.alignment = PP_ALIGN.LEFT
        r_f = p_f.add_run()
        r_f.text = f"Emberfront — Host-Authoritative Multiplayer RTS & Grounded AI Commander   |   {spec.number} / {total_slides}"
        r_f.font.name = "Calibri"
        r_f.font.size = PptxPt(10.5)
        r_f.font.color.rgb = TEXT_MUTED

        # Speaker Notes
        if spec.speaker_notes:
            notes_tf = slide.notes_slide.notes_text_frame
            notes_tf.text = spec.speaker_notes

    SLIDES_PPTX.parent.mkdir(parents=True, exist_ok=True)
    prs.save(str(SLIDES_PPTX))
    import shutil
    shutil.rmtree(REPO_ROOT / "Temp_slide_crops", ignore_errors=True)
    return {
        "output": str(SLIDES_PPTX.relative_to(REPO_ROOT)),
        "slide_count": total_slides,
        "embedded_images": embedded_images,
        "missing_images": missing_images,
    }


def main() -> None:
    report_info = build_report_docx()
    slides_info = build_slides_pptx()
    print("DOCX:", report_info)
    print("PPTX:", slides_info)


if __name__ == "__main__":
    main()
