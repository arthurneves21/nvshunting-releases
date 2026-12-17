import cairo, math, numpy as np
from PIL import Image
W, H, S = 44, 56, 8
CX, CY, R = 22.0, 35.0, 16.5      # bulbo (vidro, externo)
NW, NY0, NY1 = 10.0, 9.5, 20.5     # gargalo
def surf(): 
    s = cairo.ImageSurface(cairo.FORMAT_ARGB32, W*S, H*S); c = cairo.Context(s); c.scale(S, S); return s, c
def save(s, name):
    a = np.ndarray((H*S, W*S, 4), np.uint8, s.get_data()).copy()
    im = Image.fromarray(a[..., [2, 1, 0, 3]], 'RGBA')   # premultiplicado BGRA -> RGBA premult
    # despremultiplica para PNG normal
    arr = np.asarray(im).astype(np.float32); al = arr[..., 3:4] / 255
    arr[..., :3] = np.where(al > 0, arr[..., :3] / np.maximum(al, 1e-3), 0)
    Image.fromarray(np.clip(arr, 0, 255).astype(np.uint8), 'RGBA').resize((W*3, H*3), Image.LANCZOS).save(name)
def body(c, inset=0):
    r = R - inset; hw = NW/2 - inset
    a = math.asin(hw / r)
    c.new_path()
    c.move_to(CX - hw, NY0 + 1 + inset*0.0)
    c.line_to(CX - hw, CY - r*math.cos(a))
    c.arc_negative(CX, CY, r, -math.pi/2 - a, -math.pi/2 + a - 2*math.pi + 2*math.pi) if False else c.arc(CX, CY, r, -math.pi/2 + a + 0.0 - 2*a + 2*a - 2*a + 2*a, -math.pi/2 + a)  # placeholder
    c.close_path()
def glass_path(c, inset=0):
    r = R - inset; hw = NW/2 - inset
    a = math.asin(min(1, hw / r))
    c.new_path()
    c.move_to(CX + hw, NY0 + 1)
    c.line_to(CX + hw, CY - r*math.cos(a))
    c.arc(CX, CY, r, -math.pi/2 + a, -math.pi/2 - a + 2*math.pi)
    c.line_to(CX - hw, NY0 + 1)
    c.close_path()

# ---------- fundo do vidro ----------
s, c = surf()
glass_path(c)
g = cairo.RadialGradient(CX + 4, CY + 4, 2, CX, CY, R)
g.add_color_stop_rgba(0, 0.10, 0.10, 0.14, 0.55); g.add_color_stop_rgba(1, 0.03, 0.03, 0.05, 0.78)
c.set_source(g); c.fill()
save(s, 'potion_back.png')

# ---------- frente: vidro, rolha, base ----------
s, c = surf()
# sombra interna da borda do vidro
glass_path(c, 0.6)
lg = cairo.RadialGradient(CX, CY, R*0.55, CX, CY, R)
lg.add_color_stop_rgba(0, 1, 1, 1, 0); lg.add_color_stop_rgba(0.85, 0.75, 0.85, 1, 0.05); lg.add_color_stop_rgba(1, 0.85, 0.9, 1, 0.28)
c.set_source(lg); c.fill()
# contorno do vidro
glass_path(c, 0.5); c.set_line_width(1.25); c.set_source_rgba(0.80, 0.84, 0.90, 0.75); c.stroke()
glass_path(c, 1.5); c.set_line_width(0.6); c.set_source_rgba(0, 0, 0, 0.35); c.stroke()
# reflexo grande (arco à esquerda em cima)
c.new_path(); c.set_line_cap(cairo.LINE_CAP_ROUND)
c.arc(CX, CY, R - 4, math.radians(200), math.radians(258)); c.set_line_width(2.6); c.set_source_rgba(1, 1, 1, 0.55); c.stroke()
c.arc(CX, CY, R - 4.2, math.radians(268), math.radians(282)); c.set_line_width(1.6); c.set_source_rgba(1, 1, 1, 0.35); c.stroke()
# reflexo pequeno embaixo à direita
c.arc(CX, CY, R - 3, math.radians(20), math.radians(55)); c.set_line_width(1.2); c.set_source_rgba(1, 1, 1, 0.25); c.stroke()
# brilho pontual
rg = cairo.RadialGradient(CX - 7, CY - 8, 0, CX - 7, CY - 8, 3.2); rg.add_color_stop_rgba(0, 1, 1, 1, 0.9); rg.add_color_stop_rgba(1, 1, 1, 1, 0)
c.set_source(rg); c.arc(CX - 7, CY - 8, 3.2, 0, 7); c.fill()
# reflexo no gargalo
c.move_to(CX - NW/2 + 2, NY0 + 3); c.line_to(CX - NW/2 + 2, NY1 - 1); c.set_line_width(1.1); c.set_source_rgba(1, 1, 1, 0.45); c.stroke()
# boca (anel de vidro)
c.new_path(); c.rectangle(CX - NW/2 - 1.8, NY0 - 0.5, NW + 3.6, 3.2)
gr = cairo.LinearGradient(0, NY0 - 0.5, 0, NY0 + 2.7); gr.add_color_stop_rgba(0, 0.92, 0.94, 0.98, 0.95); gr.add_color_stop_rgba(1, 0.45, 0.48, 0.55, 0.95)
c.set_source(gr); c.fill()
# rolha
c.new_path()
cw0, cw1, cy0, cy1 = NW - 1.0, NW + 1.6, 2.0, NY0 + 0.5
c.move_to(CX - cw0/2, cy1); c.line_to(CX - cw1/2, cy0 + 1.2); c.curve_to(CX - cw1/2, cy0 - 0.3, CX + cw1/2, cy0 - 0.3, CX + cw1/2, cy0 + 1.2); c.line_to(CX + cw0/2, cy1); c.close_path()
cg = cairo.LinearGradient(CX - cw1/2, 0, CX + cw1/2, 0)
cg.add_color_stop_rgb(0, 0.45, 0.28, 0.14); cg.add_color_stop_rgb(0.35, 0.78, 0.55, 0.32); cg.add_color_stop_rgb(1, 0.38, 0.22, 0.10)
c.set_source(cg); c.fill_preserve(); c.set_line_width(0.5); c.set_source_rgba(0.2, 0.1, 0.03, 0.9); c.stroke()
rng = np.random.default_rng(3)
for i in range(14):
    x = CX + (rng.random() - .5) * cw0; y = cy0 + 1 + rng.random() * (cy1 - cy0 - 1.5)
    c.new_path(); c.arc(x, y, 0.35, 0, 7); c.set_source_rgba(0.25, 0.13, 0.05, 0.7); c.fill()
c.new_path(); c.arc(CX, cy0 + 0.7, cw1/2 - 0.4, math.pi, 2*math.pi); c.set_source_rgba(0.95, 0.78, 0.55, 0.5); c.set_line_width(0.5); c.stroke()
# base de ferro com garras
by = CY + R - 2.5
c.new_path()
c.move_to(CX - 12, by + 1.2); c.curve_to(CX - 10, by + 4.2, CX + 10, by + 4.2, CX + 12, by + 1.2)
c.line_to(CX + 13.5, by + 3.6); c.curve_to(CX + 9, by + 6.6, CX - 9, by + 6.6, CX - 13.5, by + 3.6); c.close_path()
mg = cairo.LinearGradient(0, by, 0, by + 6.5); mg.add_color_stop_rgb(0, 0.62, 0.62, 0.66); mg.add_color_stop_rgb(0.5, 0.30, 0.30, 0.34); mg.add_color_stop_rgb(1, 0.14, 0.14, 0.16)
c.set_source(mg); c.fill_preserve(); c.set_line_width(0.45); c.set_source_rgba(0.05, 0.05, 0.06, 1); c.stroke()
for sx in (-1, 0, 1):   # garras subindo no vidro
    x = CX + sx * 9.5; yb = by + (3.6 if sx else 4.6)
    c.new_path(); c.move_to(x - 1.6, yb); c.curve_to(x - 1.2, yb - 3, x - 0.2, yb - 5.2, x + (0.9 if sx <= 0 else -0.9) * 0 , yb - 6.2 + (1.5 if sx == 0 else 0)); c.curve_to(x + 0.4, yb - 4.6, x + 1.3, yb - 2.6, x + 1.6, yb); c.close_path()
    c.set_source(mg); c.fill_preserve(); c.set_source_rgba(0.05, 0.05, 0.06, 1); c.stroke()
    c.new_path(); c.arc(x, yb - 1.3, 0.55, 0, 7); c.set_source_rgba(0.85, 0.85, 0.9, 0.8); c.fill()
save(s, 'potion_front.png')
print('ok')
