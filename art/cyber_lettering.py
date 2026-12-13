from PIL import Image, ImageDraw, ImageFilter, ImageChops

# Оригинальные кириллические глифы: острые срезы, наклон и набор малых прописных.
# В растре нет ни фрагментов референса, ни стороннего шрифта.
WORD = "\u041a\u043e\u0442\u042d\u0441\u041d\u043e\u0436\u043e\u043c"
K = (54, [[(8,3),(23,0),(19,35),(44,5),(62,0),(33,48),(53,77),(35,80),(17,57),(12,78),(0,82)]], [])
O = (49, [[(10,2),(42,0),(50,12),(46,51),(38,60),(7,62),(0,50),(3,16)]],
 [(15,15),(36,13),(35,45),(13,48)])
T = (45, [[(4,5),(51,0),(46,14),(32,16),(28,58),(13,63),(18,17),(0,19)]], [])
E = (56, [[(5,8),(45,1),(57,19),(53,59),(43,75),(0,79),(7,64),(33,61),(38,47),(15,49),(20,34),(42,32),(41,19),(0,24)]], [])
C = (48, [[(12,3),(52,0),(43,15),(19,17),(14,45),(47,43),(39,58),(7,62),(0,49),(4,17)]], [])
H = (58, [[(8,8),(25,0),(20,32),(40,28),(47,6),(61,1),(52,70),(37,79),(40,45),(18,48),(14,73),(0,81)]], [])
J = (70, [[(3,3),(17,1),(32,24),(36,5),(50,0),(46,26),(66,4),(81,0),(56,34),(69,57),(54,60),(42,42),(38,58),(24,62),(29,43),(10,59),(0,62),(14,35)]], [])
M = (60, [[(7,7),(21,0),(32,28),(52,4),(65,0),(58,57),(43,62),(46,31),(29,52),(21,33),(16,57),(0,63)]], [])
SHAPES = [K,O,T,E,C,H,O,J,O,M]
CAPS = {0,3,5}

def terminal_signature(img,phase):
    w,h=img.size
    # Контур рисуется с запасом по размеру, затем уменьшается с антиалиасингом.
    letter=Image.new('L',(1750,300),0)
    pen=ImageDraw.Draw(letter)
    offset=24
    for i,(advance,solid,hole) in enumerate(SHAPES):
        cap=i in CAPS
        base=86 if cap else 80
        y_offset=5 if cap else 23
        def pts(poly):
            return [(round((offset+x + .29*(base-y))*2.65),round((y_offset+y)*2.65)) for x,y in poly]
        for shape in solid:
            pen.polygon(pts(shape),fill=255)
        if hole:
            pen.polygon(pts(hole),fill=0)
        offset+=advance+(0 if i in (0,4,7) else 2)
    letter=letter.crop(letter.getbbox())
    target=round(w*.216)
    letter=letter.resize((target,round(letter.height*target/letter.width)),Image.Resampling.LANCZOS)
    x=w-round(w*.067)-letter.width
    y=h-round(h*.075)-letter.height
    panel=Image.new('RGBA',(letter.width+80,letter.height+74))
    shadow=Image.new('L',panel.size)
    shadow.paste(letter,(41,40))
    def coat(matte,ink):
        layer=Image.new('RGBA',panel.size,ink)
        layer.putalpha(matte)
        panel.alpha_composite(layer)
    coat(shadow.filter(ImageFilter.MaxFilter(13)).filter(ImageFilter.GaussianBlur(5)),(11,9,27))
    coat(shadow.point(lambda v:v*216//255),(24,225,235))
    contour=Image.new('L',panel.size)
    contour.paste(letter,(37,35))
    coat(contour.filter(ImageFilter.MaxFilter(5)).point(lambda v:v*240//255),(25,19,27))
    coat(contour,(255,238,18))
    img=img.convert('RGBA')
    img.alpha_composite(panel,(x-37,y-35))
    return img
