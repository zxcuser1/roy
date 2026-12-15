#include "lab5_z0_sw.h"
void func1_sw(const int A[], const int B[], int prod[], int sum[], int rows) {
for(int i=0;i<rows;++i){prod[i]=A[i]*B[i];sum[i]=A[i]+B[i];}}
void func2_sw(const int prod[],int prod2[],int rows){
for(int i=0;i<rows;++i) prod2[i]=2*prod[i];}
void func3_sw(const int sum[],int sum2[],int rows){
for(int i=0;i<rows;++i) sum2[i]=sum[i]*sum[i];}
void func4_sw(const int sum2[],const int prod2[],int RES[],int rows){
for(int i=0;i<rows;++i) RES[i]=sum2[i]-prod2[i];}
void lab5_z0_sw(const int A[], const int B[], int RES[], int rows, int prod[], int sum[], int prod2[], int sum2[]){func1_sw(A,B,prod,sum,rows);func2_sw(prod,prod2,rows);func3_sw(sum,sum2,rows);func4_sw(sum2,prod2,RES,rows);}
