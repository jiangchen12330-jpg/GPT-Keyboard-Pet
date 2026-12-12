"""Bake the drinking pose from the two registered paintings. Requires Pillow and NumPy."""
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

HERE = Path(__file__).resolve().parents[1] / 'assets'
SIZE = (619, 608)
FRONT = (115, 395, 515, 601)
PATCH = (179, 247, 450, 403)
SHEET_TOP = 610
PHASES, DIRECTIONS = 9, 5

def smooth(a):
    a = np.clip(a, 0, 1)
    return a * a * (3 - 2 * a)

def lookup(data, x, y):
    y, x = np.broadcast_arrays(np.clip(y, 0, data.shape[0] - 1.001),
                               np.clip(x, 0, data.shape[1] - 1.001))
    iy, ix = y.astype(int), x.astype(int)
    fx, fy = (x - ix)[..., None], (y - iy)[..., None]
    return (data[iy, ix] * (1-fx) + data[iy, ix+1] * fx) * (1-fy) + (
        data[iy+1, ix] * (1-fx) + data[iy+1, ix+1] * fx) * fy

def separate(original):
    # Trace the OUTER edge of the mug, fingers, cuffs, chest and sleeves.
    # Fine curved portions are sampled against the dark painted outline.
    guides = [(117,570),(124,557),(133,548),(146,538),(151,526),(158,520),
              (169,515),(179,513),(184,505),(188,497),(194,491),(202,489),
              (210,488),(215,468),(220,457),(229,450),(242,446),(254,446),
              (257,432),(260,424),(266,418),(277,413),(291,409),(305,406),
              (318,405),(334,406),(348,409),(359,413),(367,418),(373,425),
              (375,435),(384,432),(392,433),(401,438),(406,444),(410,452),
              (411,459),(415,469),(420,486),(426,490),(434,490),(441,494),
              (447,502),(450,508),(458,509),(466,510),(477,515),(485,521),
              (487,530),(486,537),(492,547),(496,556),(500,565),(506,578)]
    c = np.asarray(original)
    xs = np.arange(guides[0][0], guides[-1][0]+1)
    yp = np.interp(xs, *np.asarray(guides).T)
    trace = []
    for x, pred in zip(xs, yp):
        yi = int(round(pred)); start = max(0, yi-5)
        rgba = c[start:yi+7, x]
        hits = np.flatnonzero((rgba[:,0]<108) & (rgba[:,1]<88) & (rgba[:,2]<152) & (rgba[:,3]>220))
        if len(hits):
            best = hits[np.argmin(np.abs(hits + start - pred))]
            while best > 0 and best-1 in hits:
                best -= 1
            yi = start+best
        trace.append((int(x),yi-.4))
    up = 4
    mask = Image.new('L',(SIZE[0]*up,SIZE[1]*up))
    path = trace + [(506,602),(117,602)]
    ImageDraw.Draw(mask).polygon([(round(x*up),round(y*up)) for x,y in path],fill=255)
    mask = mask.resize(SIZE,Image.Resampling.LANCZOS)
    matte = np.asarray(mask)/255
    foreground = c.copy()
    # The source stores even solid cup pigment at alpha 253. Make solid
    # interior ink opaque so moving hair cannot shimmer through the mug.
    alpha=np.where(c[:,:,3]>=245,255,c[:,:,3])
    foreground[:,:,3] = np.uint8(np.rint(alpha*matte))
    foreground[foreground[:,:,3]==0] = 0
    # Extend the occluded cheek and back hair a few pixels behind the stationary
    # foreground. It becomes visible briefly as the head turns, like a cutout rig.
    erase = np.asarray(mask.filter(ImageFilter.MaxFilter(9)))>3
    head = c.copy()
    # Pull surrounding pigment in from all directions. Row-wise extension
    # would introduce horizontal streaks behind the wrists during a turn.
    known=(~erase) & (c[:,:,3]>192)
    pigment=np.zeros_like(c[:,:,:3])
    pigment[known]=c[known,:3]
    for step in range(58):
        mass=np.asarray(Image.fromarray(np.uint8(known)*255).filter(ImageFilter.BoxBlur(3)),dtype=float)
        shell=(~known) & (mass>1)
        if not shell.any():
            break
        avg=np.asarray(Image.fromarray(pigment).filter(ImageFilter.BoxBlur(3)),dtype=float)
        pigment[shell]=np.uint8(np.clip(np.rint(avg[shell]*255/mass[shell,None]),0,255))
        known[shell]=True
    head[erase,:3]=pigment[erase]
    head[erase,3]=c[erase,3]
    head[head[:,:,3]<10] = 0
    return Image.fromarray(head),Image.fromarray(foreground).crop(FRONT)

def expression(base, new, phase, direction):
    x0,y0,x1,y1 = PATCH
    yy,xx = np.mgrid[y0:y1,x0:x1].astype(float)
    a = base[y0:y1,x0:x1].copy().astype(float)
    if phase == 0:
        return Image.fromarray(a.astype(np.uint8))
    trigger=phase
    phase=min(1,phase/.83)
    for cx,ox,shut,top,lower in (
       ([190,198,207,216,228,244,262,279,287,294],
        [183,187,196,205,220,240,258,274,281,288],
        [377,377,379,381,382,381,377,372,368,366],
        [352,349,342,333,324,318,317,320,330,332],
        [353,351,358,365,376,387,389,377,332,333]),
       ([348,353,362,375,390,407,425,436,444],
        [346,351,358,369,386,404,423,438,445],
        [363,366,369,372,373,372,368,363,361],
        [315,313,307,303,301,302,307,314,316],
        [316,315,345,369,374,371,351,316,317])):
        mix_x=(1-phase)*np.array(cx)+phase*np.array(ox)
        close_x,open_x = np.interp(xx,mix_x,cx),np.interp(xx,mix_x,ox)
        mid=np.interp(xx,mix_x,shut)
        up,dn=np.interp(xx,mix_x,top),np.interp(xx,mix_x,lower)
        peak=(1-phase)*mid+phase*up
        bottom=(1-phase)*(mid+1)+phase*dn
        # Map only the painted lids and aperture. The nose, cheeks, skull and
        # bangs remain in their original rigid coordinates throughout a blink.
        frac=np.clip((yy-peak)/np.maximum(1,bottom-peak),0,1)
        sy=np.where(yy<peak,mid+yy-peak,np.where(yy>bottom,mid+1+yy-bottom,mid+frac))
        oy=np.where(yy<peak,up+yy-peak,np.where(yy>bottom,dn+yy-bottom,up+(dn-up)*frac))
        gaze_center=250 if cx[0]<200 else 389
        iris=smooth((42-abs(open_x-gaze_center))/13)*smooth((oy-up-3)/8)*smooth((dn+1-oy)/8)
        open_pixel=lookup(new,open_x-170-4*direction*iris,oy-241)
        closed_pixel=lookup(base,close_x,sy)
        pigment=smooth(min(1,phase/.50))
        painted=closed_pixel*(1-pigment)+open_pixel*pigment
        xmask=smooth((xx-mix_x[0])/5)*smooth((mix_x[-1]-xx)/5)
        ymask=smooth((yy-peak+12)/6)*smooth((bottom+13-yy)/6)
        # Where the original lash used to sit, restore cheek pigment with a
        # sample immediately below the lash. The shadow never doubles up.
        orig_mid=np.interp(xx,cx,shut)
        below=lookup(base,xx,orig_mid+12)
        remove=smooth((xx-cx[0])/7)*smooth((cx[-1]-xx)/7)*smooth((11-abs(yy-orig_mid))/4)
        tint=remove[...,None]*smooth(min(1,phase/.2))
        a=a*(1-tint)+below*tint
        matte=(xmask*ymask)[...,None]
        a=a*(1-matte)+painted*matte
    # The artist's asymmetric brow replaces the original one in this small
    # stationary forehead patch. It is outside the moving eyelid aperture.
    brow=(smooth((xx-335)/19)*smooth((429-xx)/13)*
          smooth((yy-246)/9)*smooth((298-yy)/13)*smooth(phase))[...,None]
    a=a*(1-brow)+lookup(new,xx-170,yy-241)*brow
    # Complete the transition on the single registered painting. This removes
    # old corner ink from the neutral pose without bending the bridge or fringe.
    side=np.zeros_like(xx)
    for xc,yc in [(250,350),(390,333)]:
        side+=smooth((38-abs(xx-xc))/13)*smooth((34-abs(yy-yc))/12)
    settled=lookup(new,xx-170-4*direction*side,yy-241)
    edge=smooth((xx-x0)/9)*smooth((x1-1-xx)/9)*smooth((yy-y0)/9)*smooth((y1-1-yy)/9)
    finish=(edge*smooth((trigger-.83)/.17))[...,None]
    a=a*(1-finish)+settled*finish
    return Image.fromarray(np.uint8(np.rint(np.clip(a,0,255))))

def main():
    original=Image.open(HERE/'idle.png').convert('RGBA').crop((7,634,626,1242))
    head,fore=separate(original)
    base=np.asarray(original).astype(float)
    face=np.asarray(Image.open(HERE/'drink-look.png').convert('RGBA')).astype(float)
    w,h=PATCH[2]-PATCH[0],PATCH[3]-PATCH[1]
    sheet=Image.new('RGBA',(w*DIRECTIONS,SHEET_TOP+h*PHASES))
    sheet.paste(head,(0,0));sheet.paste(fore,(622,0))
    for frame in range(PHASES):
        for side in range(DIRECTIONS):
            art=expression(base,face,frame/(PHASES-1),side/2-1)
            sheet.paste(art,(w*side,SHEET_TOP+h*frame))
    sheet.save(HERE/'drink-layers.png',optimize=True)

if __name__=='__main__':
    main()
