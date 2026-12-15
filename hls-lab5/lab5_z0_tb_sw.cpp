#include "lab5_z0_sw.h"
#include <chrono>
#include <cstdlib>
#include <cstring>
#include <iomanip>
#include <iostream>
#include <vector>
#ifdef _OPENMP
#include <omp.h>
#define RUN lab5_z0_sw_openmp
#else
#define RUN lab5_z0_sw
#endif
bool check(const int A[],const int B[],const int RES[],int rows){
 for(int i=0;i<rows;++i) if(RES[i]!=A[i]*A[i]+B[i]*B[i]) {std::cerr<<"FAIL at i="<<i<<'\n';return false;}
 return true;
}
int main(int argc,char* argv[]){
 int rows=8192; const int runs=33; bool no_pause=false;
 if(argc>1){char* end;long n=std::strtol(argv[1],&end,10);if(end==argv[1]||*end||n<1||n>2097152){std::cerr<<"Invalid ROWS\n";return 2;}rows=n;}
 if(argc==3&&std::strcmp(argv[2],"--no-pause")==0) no_pause=true;
 else if(argc>2){std::cerr<<"Usage: program [ROWS] [--no-pause]\n";return 2;}
 std::vector<int>A(rows),B(rows),RES(rows),prod(rows),sum(rows),prod2(rows),sum2(rows);
 for(int i=0;i<rows;++i){A[i]=i%1001-500;B[i]=(i*7)%1001-500;}
#ifdef _OPENMP
 omp_set_dynamic(0);const char* mode="OpenMP";int threads=omp_get_max_threads();
#else
 const char* mode="single-thread";int threads=1;
#endif
 RUN(A.data(),B.data(),RES.data(),rows,prod.data(),sum.data(),prod2.data(),sum2.data());
 if(!check(A.data(),B.data(),RES.data(),rows))return 1;
 auto start=std::chrono::steady_clock::now();
 for(int k=0;k<runs;++k) RUN(A.data(),B.data(),RES.data(),rows,prod.data(),sum.data(),prod2.data(),sum2.data());
 auto stop=std::chrono::steady_clock::now();
 if(!check(A.data(),B.data(),RES.data(),rows))return 1;
 long long checksum=0;for(int i=0;i<rows;++i)checksum+=RES[i];
 double total_ms=std::chrono::duration<double,std::milli>(stop-start).count();
 std::cout<<"Mode: "<<mode<<"\nThreads (max): "<<threads<<"\nROWS: "<<rows<<"\nCALLS: "<<runs<<"\nCorrectness: PASS\n"<<std::fixed<<std::setprecision(6)<<"Total time: "<<total_ms<<" ms\nAverage time: "<<total_ms/runs<<" ms\nChecksum: "<<checksum<<'\n';
 if(!no_pause){std::cout<<"Press Enter to exit...";std::cin.get();}return 0;
}
