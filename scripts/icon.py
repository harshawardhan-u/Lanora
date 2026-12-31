# Draws the app icon: a pointer on dark glass, with the dots of the mouse pad lit up around it. For Windows (.ico) and Android.
from PIL import Image, ImageDraw, ImageFilter, ImageFont
import os
BASE=(18,21,29); INK=(240,242,247); ICE=(143,180,255)
def mix(a,b,t): return tuple(int(x+(y-x)*t) for x,y in zip(a,b))
def arrow(cx,cy,u):  # the classic pointer, tip up left; cx,cy is the middle of the shape
    p=[(0,0),(0,17),(4.2,13.2),(7,19.4),(9.8,18.2),(7.1,12.2),(12.6,12)]; return [(cx+(x-5.6)*u,cy+(y-9.2)*u) for x,y in p]
def field(w,h,tip,gap,reach,back=BASE,dots=True):
    im=Image.new('RGB',(w,h),back)
    glow=Image.new('L',(w,h),0); ImageDraw.Draw(glow).ellipse((tip[0]-reach,tip[1]-reach,tip[0]+reach,tip[1]+reach),fill=120); glow=glow.filter(ImageFilter.GaussianBlur(reach*.42)); im.paste(ICE,(0,0),glow.point(lambda v:int(v*.62)))
    if dots:
        d=ImageDraw.Draw(im); y=gap/2
        while y<h:
            x=gap/2
            while x<w:
                t=max(0,1-(((x-tip[0])**2+(y-tip[1])**2)**.5)/(reach*1.15)); r=gap*(.07+.11*t); d.ellipse((x-r,y-r,x+r,y+r),fill=mix(mix(back,INK,.17),INK,t*.95)); x+=gap
            y+=gap
    return im
def pointer(im,cx,cy,u,line=1.5):
    sh=Image.new('L',im.size,0); ImageDraw.Draw(sh).polygon([(x+u*.5,y+u*1.4) for x,y in arrow(cx,cy,u)],fill=150); im.paste((0,0,0),(0,0),sh.filter(ImageFilter.GaussianBlur(u*1.3)))
    d=ImageDraw.Draw(im); p=arrow(cx,cy,u); d.line(p+[p[0],p[1]],fill=BASE,width=max(1,int(u*line*2)),joint='curve'); d.polygon(p,fill=INK)
def app(size):
    S=size*4 if size>64 else size*8; small=size<40; im=field(S,S,(S*.40,S*.36),S/7.0,S*.42,dots=not small); pointer(im,S*.53,S*.53,S*(.036 if small else .029))
    m=Image.new('L',(S,S),0); ImageDraw.Draw(m).rounded_rectangle((0,0,S-1,S-1),S*.235,fill=255); out=Image.new('RGBA',(S,S)); out.paste(im,(0,0),m)
    d=ImageDraw.Draw(out); 
    if not small: d.rounded_rectangle((S*.008,S*.008,S*.992,S*.992),S*.228,outline=(255,255,255,46),width=max(1,int(S*.011)))
    return out.resize((size,size),Image.LANCZOS)
if __name__=='__main__':
    big=[app(s) for s in(256,128,64,48,32,24,20,16)]; big[0].save('laptop/assets/lanora.ico',append_images=big[1:],sizes=[(b.width,b.height) for b in big]); big[0].save('build/icon.png')
    r='android/app/src/main/res/drawable-nodpi/'; os.makedirs(r,exist_ok=True)
    S=864; im=field(S,S,(S*.43,S*.40),S/11.0,S*.27); pointer(im,S*.515,S*.515,S*.0185); im.resize((432,432),Image.LANCZOS).save(r+'icon.png')
    W,H=1280,720; im=field(W,H,(W*.25,H*.42),H/9.0,H*.42); pointer(im,W*.30,H*.53,H*.021); ImageDraw.Draw(im).text((W*.46,H*.5),'Lanora',font=ImageFont.truetype('laptop/assets/LanoraAnek-Wide.ttf',190),fill=INK,anchor='lm'); im.resize((640,360),Image.LANCZOS).save(r+'banner.png')
    sheet=Image.new('RGB',(900,300),(120,125,135)); x=10
    for b in big: sheet.paste(b,(x,20),b); x+=b.width+14
    sheet.save('build/icons.png'); Image.open(r+'banner.png').save('build/banner.png')
