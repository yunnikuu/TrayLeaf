#include <windows.h>
#include <vector>
#include <algorithm>
#include <cstdlib>
#include <iostream>
#include "../installer/DesktopPlacement.h"
int main(){int pass=0,fail=0;auto check=[&](bool x,const char* n){std::cout<<(x?"PASS ":"FAIL ")<<n<<"\n";if(!x)fail++;else pass++;};
POINT next={},step={75,98};std::vector<RECT> work={{0,0,1920,1032}};
std::vector<POINT> items;
for(int x=0;x<5;x++)for(int y=0;y<(x==4?5:10);y++)items.push_back({x*75,y*98});
items.push_back({1800,882});
auto choose=[&](bool exists,POINT old,bool automatic){return DesktopChoosePosition(items,step,work,exists,old,automatic,next);};
check(choose(false,{},false)&&next.x==300&&next.y==490,"screenshot-first-gap-column-five-row-six");
check(choose(true,{1800,980},false)&&next.x==300&&next.y==490,"repair-shortcut-overlapping-taskbar");
check(choose(true,{1800,686},false)&&next.x==1800&&next.y==686,"retain-valid-position-on-upgrade");
check(choose(true,{0,0},false)&&next.x==300&&next.y==490,"skip-occupied-captured-position");
check(!choose(true,{1500,0},true)&&!choose(false,{},true),"respect-automatic-arrangement");
std::reverse(items.begin(),items.end());check(choose(false,{},false)&&next.x==300&&next.y==490,"independent-of-enumeration-order");
work={{0,0,150,210}};items={{0,0},{0,98},{75,0},{75,98}};
check(!choose(false,{},false),"no-placement-for-full-work-area");
work.push_back({500,200,700,420});check(choose(false,{},false)&&next.x==500&&next.y==200,"second-display-skips-gap");
work={{32,40,250,340}};items={{36,44},{111,44}};check(choose(false,{},false)&&next.x==36&&next.y==142,"offset-grid-and-left-top-taskbar");
work={{0,0,3840,2040}};step={150,196};items={{0,0},{0,196},{3600,1764}};check(choose(false,{},false)&&next.x==0&&next.y==392,"high-dpi-left-first");
items.clear();check(choose(false,{},false)&&next.x==0&&next.y==0,"empty-desktop");
step={0,100};check(!choose(false,{},false),"invalid-spacing-delegated");
std::vector<int> events;
auto redraw=[&](bool on){events.push_back(on?4:1);return true;};
check(DesktopPublishAtomically(redraw,[&](){events.push_back(2);return true;},[&](){events.push_back(3);return true;})&&events==std::vector<int>({1,2,3,4}),"publish-position-before-first-repaint");
events.clear();check(!DesktopPublishAtomically(redraw,[&](){events.push_back(2);return false;},[&](){events.push_back(3);return true;})&&events==std::vector<int>({1,2,4}),"save-failure-always-restores-redraw");
events.clear();check(DesktopPublishAtomically([](bool){return false;},[&](){events.push_back(2);return true;},[&](){return true;})&&events==std::vector<int>({2}),"shortcut-saved-without-redraw-guard");
events.clear();try{DesktopPublishAtomically(redraw,[&]()->bool{throw 1;},[](){return true;});}catch(...){}check(events==std::vector<int>({1,4}),"exceptions-restore-desktop-redraw");
events.clear();check(DesktopPublishAtomically(redraw,[](){return true;},[](){return false;})&&events==std::vector<int>({1,4}),"position-failure-restores-desktop-redraw");
std::cout<<"RESULT passed="<<pass<<" failed="<<fail<<"\n";return fail?1:0;}
