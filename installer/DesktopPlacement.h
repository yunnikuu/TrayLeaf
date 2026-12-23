#pragma once
#include <windows.h>
#include <vector>
#include <algorithm>
#include <map>
#define TRAYLEAF_GRID_PLACEMENT 1

// Coordinates are in Explorer's desktop view, not the virtual screen bounding box.
// Infer the grid inset from the most common alignment, not from a stray icon.
inline LONG DesktopGridInset(const std::vector<POINT>& items,const RECT& work,LONG step,bool horizontal){
 std::map<LONG,size_t> votes;
 for(const auto& p:items){
  if(p.x<work.left||p.x>=work.right||p.y<work.top||p.y>=work.bottom)continue;
  LONG offset=horizontal?p.x-work.left:p.y-work.top;
  ++votes[offset%step];
 }
 LONG best=0;size_t frequency=0;
 for(const auto& entry:votes)if(entry.second>frequency){frequency=entry.second;best=entry.first;}
 return best;
}
inline bool DesktopCellFree(const std::vector<POINT>& items,POINT step,const RECT& work,POINT p){
 if(p.x<work.left||p.y<work.top||p.x>work.right-step.x||p.y>work.bottom-step.y)return false;
 for(const auto& other:items){
  // Also protect manually positioned icons between grid lines.
  LONGLONG dx=(LONGLONG)other.x-p.x,dy=(LONGLONG)other.y-p.y;
  if(dx>-step.x&&dx<step.x&&dy>-step.y&&dy<step.y)return false;
 }
 return true;
}
inline bool DesktopChoosePosition(const std::vector<POINT>& items,POINT step,const std::vector<RECT>& areas,
                                  bool hasPrevious,POINT previous,bool autoArrange,POINT& next){
 if(autoArrange||step.x<=0||step.y<=0)return false;
 if(hasPrevious)for(const auto& work:areas)if(DesktopCellFree(items,step,work,previous)){next=previous;return true;}
 // Fill a column from the top before going right. Only complete cells are eligible.
 for(const auto& work:areas){
  LONG left=work.left+DesktopGridInset(items,work,step.x,true);
  LONG top=work.top+DesktopGridInset(items,work,step.y,false);
  for(LONG x=left;x<=work.right-step.x;x+=step.x){
   for(LONG y=top;y<=work.bottom-step.y;y+=step.y){
    POINT p={x,y};if(DesktopCellFree(items,step,work,p)){next=p;return true;}
   }
  }
 }
 return false; // Let Explorer handle a full desktop. Never rearrange other shortcuts.
}

// Placement and repaint are best effort. A saved shortcut must survive either failure.
template<class Redraw,class Publish,class Position>
bool DesktopPublishAtomically(Redraw redraw,Publish publish,Position position){
 bool guarded=redraw(false),saved=false;
 try{saved=publish();if(saved&&guarded)position();}catch(...){if(guarded)redraw(true);throw;}
 if(guarded)redraw(true);
 return saved;
}
