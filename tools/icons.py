"""Create the product's bracket/cursor mark. Build-time only, requires Pillow."""
from pathlib import Path
from PIL import Image, ImageDraw
base = Path(__file__).resolve().parent.parent
icons = base / 'extension/icons'
icons.mkdir(exist_ok=True)
im = Image.new('RGBA', (512, 512))
draw = ImageDraw.Draw(im)
draw.rounded_rectangle((0, 0, 511, 511), 116, fill='#2449ec')
for line in [[(188,103),(103,103),(103,188)],[(324,103),(408,103),(408,188)],[(103,324),(103,408),(188,408)]]:
    draw.line(line, fill='white', width=42, joint='curve')
    for x,y in line: draw.ellipse((x-20,y-20,x+20,y+20), fill='white')
draw.polygon([(208,202),(426,277),(340,316),(298,417)],fill='#d7fa76')
for size in [16,32,48,128]:
    im.resize((size,size),Image.Resampling.LANCZOS).save(icons/f'{size}.png')
(base/'native').mkdir(exist_ok=True)
im.save(base/'native/app.ico',sizes=[(s,s) for s in (16,24,32,48,64,128,256)])
